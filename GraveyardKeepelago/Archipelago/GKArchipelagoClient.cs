using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Archipelago.MultiClient.Net;
using Archipelago.MultiClient.Net.BounceFeatures.DeathLink;
using Archipelago.MultiClient.Net.MessageLog.Messages;
using GraveyardKeepelago.Items.Grants;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Items.Traps;
using GraveyardKeepelago.Archipelago.ConnectionResults;
using GraveyardKeepelago.Deathlink;
using GraveyardKeepelago.Locations;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Progression;
using GraveyardKeepelago.Technologies;
using GraveyardKeepelago.Journal;
using GraveyardKeepelago.Goals;
using Archipelago.MultiClient.Net.Enums;
using Archipelago.MultiClient.Net.Packets;
using HarmonyLib;
using KaitoKid.ArchipelagoUtilities.Net.Client;
using KaitoKid.ArchipelagoUtilities.Net.Client.ConnectionResults;
using KaitoKid.Utilities.Interfaces;
using ReceivedItemManager = GraveyardKeepelago.Items.Receiving.APItemManager;

namespace GraveyardKeepelago.Archipelago
{
    // Most of this class is based on the Stardew Archipelago Mod: https://github.com/agilbert1412/StardewArchipelago/blob/main/StardewArchipelago/Archipelago/StardewArchipelagoClient.cs
    public class GKArchipelagoClient : ArchipelagoClient
    {
        private const int ReconnectRejected = 2;

        private readonly Harmony _harmony;
        private DeathManager _deathManager;
        private GameSave _checkSave;
        private SaveBoundLocationChecks _saveChecks;
        private LocationTriggerService _locationTriggers;
        private TechnologyGameChecks _technologyChecks;
        private TechnologyRewardPreviews _technologyPreviews;
        private ItemPacketReceiver _previewReceiver;
        private int _reconnectResult;
        private readonly object _itemReceiverLock = new();
        private volatile ItemPacketReceiver _itemPackets;
        private ReceivedItemManager _receivedItems;
        private GrantContext _grantContext;
        private GoalManager _goalManager;
        private SlotData _goalSlot;
        internal JournalHistory Journal { get; }
        private readonly Func<string, string> _redactJournal;
        internal PendingTrapRunner PendingTraps { get; private set; }
        
        public override string GameName => "Graveyard Keeper";
        public override string ModName => "GraveyardKeepelago";
        public override string ModVersion => PluginInfo.PLUGIN_VERSION;

        public SlotData SlotData => (SlotData)_slotData;
        internal QuestFlowChecks QuestFlowChecks { get; } = new QuestFlowChecks();
        internal ItemPacketReceiver ItemPackets => _itemPackets;
        internal ReceivedItemManager ReceivedItems => _receivedItems;
        internal GrantContext ItemGrantContext => _grantContext;
        private NativeUnlockOwnership _unlockOwnership;
        internal UnlockOwnership GetUnlockOwnership(GameSave save)
            => IsCurrentCheckSave(save) ? _unlockOwnership?.Ownership : null;
        private readonly GraveyardKeepelago.Utilities.DiagnosticLog _diagnostics;

        public GKArchipelagoClient(ILogger logger, Harmony harmony, Action itemReceivedFunction, string journalDirectory = null) :
            base(logger,
                new GKDataPackageCache("graveyard_keeper", "BepInEx", "plugins", "GraveyardKeepelago", "IdTables"),
                itemReceivedFunction)
        {
            _harmony = harmony;
            _diagnostics = new GraveyardKeepelago.Utilities.DiagnosticLog(Logger.LogInfo);
            _redactJournal = logger is ConnectionLogger protectedLogger ? protectedLogger.Redact : text => text;
            Journal = new JournalHistory(journalDirectory, Logger.LogWarning);
        }

        protected override void InitializeSlotData(string slotName, Dictionary<string, object> slotDataFields)
        {
            _slotData = new SlotData(slotName, slotDataFields, Logger);
        }

        public override ConnectionResult ConnectToMultiworld(ArchipelagoConnectionInfo connectionInfo)
        {
            ClearSaveChecks();
            var baseResult = base.ConnectToMultiworld(connectionInfo);
            if (!baseResult.Success)
                return baseResult;

            var slot = SlotData;
            var versionRejection = GetConnectionRejection(slot);
            if (versionRejection != null)
            {
                DisconnectPermanently();
                return versionRejection;
            }

            var dlcRejection = GetDLCRejection(slot);
            if (dlcRejection != null)
            {
                DisconnectPermanently();
                return dlcRejection;
            }

            var receiver = StartReceivingItems(slot);
            // Both contract and native DLC checks above completed on this thread.
            receiver?.TryValidateSession(() => IsCurrentItemConnectionCandidate(receiver), () => true);
            return baseResult;
        }

        private ItemPacketReceiver StartReceivingItems(SlotData slot)
        {
            if (!IsConnected || slot == null || !slot.HasDataVersion)
                return null;

            var session = GetSession();
            if (session == null)
                return null;

            ItemPacketReceiver receiver;
            lock (_itemReceiverLock)
            {
                if (!IsConnected || !ReferenceEquals(GetSession(), session) || !session.Socket.Connected || SlotData != slot)
                    return null;

                var previous = _itemPackets;
                receiver = new ItemPacketReceiver(session, slot, _redactJournal, Logger.LogInfo);
                _itemPackets = receiver;
                previous?.Dispose();
            }

            try
            {
                receiver.RequestInitialHistory();
            }
            catch (Exception ex)
            {
                Logger.LogWarning($"Could not request the initial AP item history: {ex.Message}");
            }
            return receiver;
        }

        // Initial login and reconnect must use the same fail-closed contract check.
        internal static FailedConnectionResult GetConnectionRejection(SlotData slot, SlotData previous = null)
            => slot == null ? new FailedConnectionResult("The server supplied no Graveyard Keeper slot data.")
                : slot.GetConnectionRejection(previous);

        // Native availability checks run only on the game thread.
        private FailedConnectionResult GetDLCRejection(SlotData slot)
            => slot.DLCs.IsDLCStateCorrect(out var missing) ? null : new MissingDLCsConnectionResult(missing);

        private void StopReceivingItems()
        {
            lock (_itemReceiverLock)
            {
                var receiver = _itemPackets;
                _itemPackets = null;
                receiver?.Dispose();
            }
        }

        internal LocationTriggerService GetLocationTriggers(GameSave save)
            => IsCurrentCheckSave(save) ? _locationTriggers : null;

        internal TechnologyGameChecks GetTechnologyChecks(GameSave save)
            => IsCurrentCheckSave(save) ? _technologyChecks : null;

        internal TechnologyRewardPreviews GetTechnologyPreviews(GameSave save)
        {
            var receiver = _itemPackets;
            if (!IsCurrentCheckSave(save) || _receivedItems == null || !IsCurrentItemSave(receiver, _receivedItems)) return null;
            if (!ReferenceEquals(_previewReceiver, receiver))
            {
                var helper = receiver.Session.Locations;
                var active = helper.AllLocations.ToDictionary(id => helper.GetLocationNameFromId(id, GameName), id => id);
                _technologyPreviews = new TechnologyRewardPreviews(TechnologyCatalog.LoadDefault(), active,
                    receiver.Slot.DLCs.IsContentEnabled, ids => ServerRewardPreviewSource.Read(helper, ids), Logger.LogWarning,
                    new RewardPreviewIconPolicy(ClientContractLoader.LoadDefault(), GameName, receiver.Slot.DLCs.IsContentEnabled));
                _previewReceiver = receiver;
            }
            return _technologyPreviews;
        }

        private bool IsCurrentCheckSave(GameSave save)
            => save != null && ReferenceEquals(_checkSave, save) && ReferenceEquals(MainGame.me?.save, save);

        internal bool IsSaveBound(GameSave save) => _saveChecks != null && IsCurrentCheckSave(save);

        internal void UpdateJournal()
        {
            if (_saveChecks == null || !IsCurrentCheckSave(_checkSave)) { Journal.Leave(); return; }
            var identity = _saveChecks.Progress.Identity;
            Journal.Bind(identity.Seed, identity.Team, identity.Slot);
            var receiver = _itemPackets;
            if (_receivedItems != null && IsCurrentItemSave(receiver, _receivedItems)) Journal.Append(receiver.Journal.Drain());
        }

        internal JournalComposer CreateJournalComposer()
        {
            var receiver = _itemPackets;
            var manager = _receivedItems;
            var save = _checkSave;
            var key = Journal.Key;
            var session = receiver?.Session;
            bool Current() => key != null && Journal.Key == key && manager != null &&
                IsCurrentCheckSave(save) && IsCurrentItemSave(receiver, manager);
            var completion = Current() ? JournalCompletion.ForSlot(
                ClientContractLoader.LoadDefault(), receiver.Slot.DLCs.IsContentEnabled,
                session.Locations.AllLocations.Select(id => session.Locations.GetLocationNameFromId(id, GameName))) : null;
            if (Current()) receiver.SentInputs.Bind(save);
            return new JournalComposer(Current, text => session.Say(text), completion, receiver?.SentInputs);
        }

        internal void BindSaveChecks(GameSave save, bool newSave)
        {
            if (save == null || ReferenceEquals(_checkSave, save) || !IsConnected ||
                GetConnectionRejection(SlotData) != null)
                return;

            ClearSaveChecks();
            if (!SlotData.HasDataVersion)
            {
                try
                {
                    var legacySession = GetSession();
                    if (legacySession == null || !legacySession.Socket.Connected || legacySession.ConnectionInfo.Game != GameName)
                        return;
                    _saveChecks = SaveBoundLocationChecks.Bind(save.unlocked_phrases, GetIdentity(legacySession),
                        new Dictionary<string, long>(), newSave);
                    _checkSave = save;
                    _goalManager = new GoalManager();
                    _goalSlot = SlotData;
                }
                catch (InvalidDataException ex)
                {
                    ClearSaveChecks();
                    Logger.LogError($"Archipelago progress could not be bound to this save: {ex.Message}");
                }
                return;
            }
            var connection = _itemPackets;
            if (!IsCurrentItemConnection(connection))
                return;

            var session = connection.Session;
            try
            {
                var active = session.Locations.AllLocations.ToDictionary(
                    id => session.Locations.GetLocationNameFromId(id, GameName), id => id);
                var contract = ClientContractLoader.LoadDefault();
                var catalog = TechnologyCatalog.LoadDefault();
                var registry = new LocationTriggerRegistry(contract, active.Keys, catalog);
                var saveChecks = SaveBoundLocationChecks.Bind(save.unlocked_phrases, GetIdentity(session), active, newSave, Logger.LogInfo);
                var triggers = new LocationTriggerService(saveChecks, registry, Logger.LogInfo,
                    name => saveChecks.Progress.Data.Checks.Contains(name));
                var enabledItems = contract.Items.Values.Where(item => connection.Slot.DLCs.IsContentEnabled(item.DLC)).ToArray();
                _technologyChecks = new TechnologyGameChecks(triggers, catalog, enabledItems,
                    GameBalance.me.techs_data.Select(tech => tech.flowscript).Where(script => !string.IsNullOrEmpty(script)));
                var grantFactory = new ItemGrantFactory(enabledItems, Logger);
                _receivedItems = new ReceivedItemManager(saveChecks.Progress, grantFactory.Create, id => session.Players.GetPlayerAlias(id), Logger.LogInfo);
                _grantContext = new GrantContext(save, Logger);
                PendingTraps = new PendingTrapRunner(saveChecks.Progress, saveChecks.Progress.Store,
                    NativeMonsterTrap.Prepare, Logger.LogError, UnityEngine.Time.unscaledTime);
                _locationTriggers = triggers;
                _saveChecks = saveChecks;
                _checkSave = save;
                _unlockOwnership = new NativeUnlockOwnership(save, new UnlockOwnership(enabledItems, saveChecks.Progress.Data.Receipts, Logger.LogInfo));
                _diagnostics.Write("save-bound", new { newSave, checks = saveChecks.Progress.Data.Checks.Count,
                    receipts = saveChecks.Progress.Data.Receipts.Count, interrupted = saveChecks.Progress.Data.InterruptedReceipt,
                    pendingTraps = saveChecks.Progress.Data.PendingTraps.Count });
                QuestFlowChecks.StartSlot(triggers, () => ReferenceEquals(MainGame.me?.save, save));
                SyncSaveChecks(session);
            }
            catch (InvalidDataException ex)
            {
                ClearSaveChecks();
                Logger.LogError($"Archipelago progress could not be bound to this save: {ex.Message}");
            }
        }

        internal void ClearSaveChecks()
        {
            _unlockOwnership?.Dispose();
            _unlockOwnership = null;
            if (_checkSave != null) _diagnostics.Write("save-left", new { });
            _itemPackets?.SentInputs.Clear();
            Journal.Leave();
            QuestFlowChecks.Clear();
            _locationTriggers = null;
            _technologyChecks = null;
            _technologyPreviews = null;
            _previewReceiver = null;
            _saveChecks?.Disconnect();
            _saveChecks = null;
            _checkSave = null;
            _receivedItems?.StopActiveGrant();
            _receivedItems?.Notifications.Clear();
            _receivedItems = null;
            _grantContext = null;
            PendingTraps = null;
            _goalManager = null;
            _goalSlot = null;
            Interlocked.Exchange(ref _reconnectResult, 0);
        }

        internal void UpdateSaveChecks()
        {
            _diagnostics.State("connection", "connection", new { connected = IsConnected,
                validated = IsCurrentItemConnection(_itemPackets), boundSave = IsSaveBound(MainGame.me?.save) });
            var reconnectResult = Interlocked.Exchange(ref _reconnectResult, 0);
            if (reconnectResult == ReconnectRejected)
            {
                ClearSaveChecks();
                return;
            }

            var receiver = _itemPackets;
            var reconnected = false;
            if (receiver != null && !receiver.IsSessionValidated)
            {
                FailedConnectionResult rejection = null;
                reconnected = receiver.TryValidateSession(() => IsCurrentItemConnectionCandidate(receiver), () =>
                {
                    rejection = GetConnectionRejection(receiver.Slot, _goalSlot) ?? GetDLCRejection(receiver.Slot);
                    return rejection == null;
                });
                if (!reconnected)
                {
                    // A stale validation must never disconnect a newer session.
                    if (rejection != null && IsCurrentItemConnectionCandidate(receiver))
                    {
                        Logger.LogError(rejection.Message);
                        ClearSaveChecks();
                        DisconnectPermanently();
                    }
                    return;
                }
            }
            if (_saveChecks == null) return;
            if (!ReferenceEquals(_checkSave, MainGame.me?.save))
            {
                ClearSaveChecks();
                return;
            }

            if (reconnected && IsCurrentItemConnection(receiver))
            {
                if (SlotData.HasDataVersion) SyncSaveChecks(receiver.Session);
                else
                {
                    var session = GetSession();
                    if (session == null || _saveChecks.Progress.Identity != GetIdentity(session)) ClearSaveChecks();
                }
                if (_saveChecks != null)
                {
                    _goalManager = new GoalManager();
                    _goalSlot = SlotData;
                }
            }
        }

        internal void UpdateGoalCompletion(float now)
        {
            var session = GetSession();
            var save = _checkSave;
            var slot = SlotData;
            bool IsReady() => _goalManager != null && _saveChecks != null && IsCurrentCheckSave(save) &&
                IsConnected && session != null && ReferenceEquals(GetSession(), session) && session.Socket.Connected &&
                (!slot.HasDataVersion || IsCurrentItemConnection(_itemPackets)) &&
                session.ConnectionInfo.Game == GameName && slot == SlotData && slot == _goalSlot &&
                slot.GetGoalRejection() == null && _saveChecks.Progress.Identity == GetIdentity(session);
            if (!IsReady()) return;
            _goalManager.Update(now, IsReady, () =>
            {
                float? rating = null;
                if (slot.Goal == Goal.Graveyard)
                {
                    var zone = WorldZone.GetZoneByID("graveyard", false);
                    if (zone != null) rating = zone.GetTotalQuality();
                }
                return GoalManager.IsComplete(slot.Goal, slot.GraveyardGoalRating, save.completed_one_time_crafts, rating);
            }, () => session.Socket.SendPacketAsync(new StatusUpdatePacket { Status = ArchipelagoClientState.ClientGoal }),
                Logger.LogWarning, Logger.LogInfo);
        }

        private bool IsCurrentItemConnection(ItemPacketReceiver receiver)
            => receiver?.IsSessionValidated == true && IsCurrentItemConnectionCandidate(receiver);

        internal SaveStartupGuard GetSaveStartupGuard()
        {
            if (!IsConnected) return null;
            var receiver = _itemPackets;
            if (!IsCurrentItemConnection(receiver))
                throw new InvalidDataException("The Archipelago connection has not finished validation. Reconnect before starting a save.");
            var identity = GetIdentity(receiver.Session);
            return new SaveStartupGuard(identity.Seed, identity.Team, identity.Slot);
        }

        private bool IsCurrentItemConnectionCandidate(ItemPacketReceiver receiver)
        {
            if (receiver == null || receiver != _itemPackets || !IsConnected)
                return false;

            if (!ReferenceEquals(GetSession(), receiver.Session) || !receiver.Session.Socket.Connected || receiver.Slot != SlotData)
                return false;

            return receiver.Session.ConnectionInfo.Game == GameName;
        }

        internal bool IsCurrentItemSave(ItemPacketReceiver receiver, ReceivedItemManager manager)
        {
            if (manager != _receivedItems || !IsCurrentItemConnection(receiver))
                return false;

            return IsCurrentCheckSave(_checkSave) && _saveChecks.Progress.Identity == GetIdentity(receiver.Session);
        }
        private void SyncSaveChecks(IArchipelagoSession session)
        {
            var receiver = _itemPackets;
            if (session == null || !IsCurrentItemConnection(receiver) || !ReferenceEquals(receiver.Session, session))
                return;

            var activeIDs = new HashSet<long>(session.Locations.AllLocations);
            if (SlotData?.HasDataVersion != true ||
                !_saveChecks.Connect(GetIdentity(session), ids => _ = SendSaveChecks(session, activeIDs, ids)))
            {
                ClearSaveChecks();
                Logger.LogError("Archipelago check recording stopped because the connected slot changed.");
            }
            else
            {
                var identity = GetIdentity(session);
                _diagnostics.Write("session-bound", new { seed = identity.Seed, team = identity.Team, slot = identity.Slot,
                    sessionKey = JournalHistory.IdentityKey(identity.Seed, identity.Team, identity.Slot),
                    apworldVersion = SlotData.MultiworldVersion, dataVersion = SlotData.DataVersion,
                    goal = SlotData.Goal.ToString(), graveyardTarget = SlotData.GraveyardGoalRating,
                    strangerSins = SlotData.DLCs.IsContentEnabled("STRANGER_SINS"),
                    gameOfCrone = SlotData.DLCs.IsContentEnabled("GAME_OF_CRONE"),
                    betterSaveSoul = SlotData.DLCs.IsContentEnabled("BETTER_SAVE_SOUL"), activeLocations = activeIDs.Count });
                _goalManager = new GoalManager();
                _goalSlot = SlotData;
            }
        }

        private async Task SendSaveChecks(IArchipelagoSession session, HashSet<long> activeIDs, long[] ids)
        {
            // Use the validated session directly. The legacy report method can reconnect.
            if (!session.Socket.Connected)
                return;

            var active = ids.Where(activeIDs.Contains).ToArray();
            if (active.Length == 0)
                return;

            try
            {
                var identity = GetIdentity(session);
                var sessionKey = JournalHistory.IdentityKey(identity.Seed, identity.Team, identity.Slot);
                _diagnostics.Write("checks-send-started", new { sessionKey, ids = active });
                await session.Locations.CompleteLocationChecksAsync(active).ConfigureAwait(false);
                _diagnostics.Write("checks-send-completed", new { sessionKey, ids = active });
            }
            catch (Exception ex)
            {
                _diagnostics.Write("checks-send-failed", new { ids = active, reason = ex.Message });
                Logger.LogWarning($"Archipelago check transmission failed. Saved checks can be resent on reconnect: {ex.Message}");
            }
        }

        private static (string Seed, int Team, int Slot) GetIdentity(IArchipelagoSession session)
            => (session.RoomState.Seed, session.ConnectionInfo.Team, session.ConnectionInfo.Slot);

        protected override void InitializeDeathLink()
        {
            base.InitializeDeathLink();
            // Menu login and retries must not install native hooks for an unsupported feature.
            if (!DeathLink) return;
            _deathManager = new DeathManager(this.Logger, _harmony, this);
            _deathManager.HookIntoDeathLinkEvents();
        }

        protected override void OnMessageReceived(LogMessage message)
        {
            var fullMessage = string.Join(" ", message.Parts.Select(str => str.Text));
            this.Logger.LogInfo($"Message received: {fullMessage}");

            switch (message)
            {
                case AdminCommandResultLogMessage:
                case ChatLogMessage chatMessage:
                    return;
                case CollectLogMessage:
                case CommandResultLogMessage:
                case CountdownLogMessage:
                case GoalLogMessage:
                    return;
                case HintItemSendLogMessage:
                    return;
                case ItemCheatLogMessage:
                case ItemSendLogMessage itemSendLogMessage:
                    return;
                case JoinLogMessage:
                case LeaveLogMessage:
                    return;
                case ReleaseLogMessage:
                    return;
                case ServerChatLogMessage:
                    return;
                case TagsChangedLogMessage:
                case TutorialLogMessage:
                    return;
            }
        }

        protected override void OnPacketReceived(ArchipelagoPacketBase packet)
        {
        }

        protected override void KillPlayerDeathLink(DeathLink deathlink)
        {
            this.Logger.LogInfo("DeathLink received: " + deathlink.ToString());
            DeathManager.ReceiveDeathLink();
        }

        public override void DisconnectAndCleanup()
        {
            StopReceivingItems();
            base.DisconnectAndCleanup();
            _deathManager = null;
        }

        protected override void OnError(string reason, Exception e = null)
        {
            Logger.LogError(e == null ? $"OnErrorReceived: {reason}" : $"OnErrorReceived: {e?.Message} {reason}");
            base.OnError(reason, e);
        }

        protected override void OnReconnectFailure()
        {
            base.OnReconnectFailure();
        }

        protected override void OnReconnectSuccess()
        {
            StopReceivingItems();
            var slot = SlotData;
            var rejection = GetConnectionRejection(slot, _goalSlot);
            if (rejection != null)
            {
                Logger.LogError(rejection.Message);
                DisconnectPermanently();
                Interlocked.Exchange(ref _reconnectResult, ReconnectRejected);
                return;
            }

            StartReceivingItems(slot);
            // The new receiver stays unvalidated until UpdateSaveChecks runs.
            // Readiness lives on that receiver, so changing saves cannot lose it.
            base.OnReconnectSuccess();
        }

        /*
        private ScoutingPreference ShouldHint(bool createAsHint)
        {
            if (!createAsHint)
                return ScoutingPreference.DontHint;

            var session = GetSession();
            if (!MakeSureConnected() || session == null)
                return ScoutingPreference.DontHint;

            // TODO: depend on the player's/world's settings
            return ScoutingPreference.HintEverything;
        }

        private ScoutedLocation ScoutGKLocation(string locationName, bool createAsHint = false)
        {
            var scoutBehavior = ShouldHint(createAsHint);
            ScoutedLocation scoutedLocation;
            if (scoutBehavior == ScoutingPreference.HintEverything)
                scoutedLocation = ScoutSingleLocation(locationName, true);
            else
            {
                scoutedLocation = ScoutSingleLocation(locationName, false);
                if (scoutedLocation == null)
                    return null;
                var shouldHint = ShouldHintAfterScouting(scoutBehavior, scoutedLocation);
                if (shouldHint)
                    ScoutSingleLocation(locationName, true);
            }

            return scoutedLocation;
        }
        */

        public GKDataPackageCache DataPackageCache => (GKDataPackageCache)LocalDataPackage;
    }
}
