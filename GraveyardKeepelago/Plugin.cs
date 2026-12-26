using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Archipelago.MultiClient.Net.Models;
using BepInEx;
using BepInEx.Configuration;
using GraveyardKeepelago.Archipelago;
using GraveyardKeepelago.GameModifications;
using GraveyardKeepelago.GameModifications.Patches;
using GraveyardKeepelago.GameModifications.UI;
using GraveyardKeepelago.Items;
using GraveyardKeepelago.Journal;
using GraveyardKeepelago.Items.Notifications;
using GraveyardKeepelago.Items.Traps;
using GraveyardKeepelago.Locations;
using GraveyardKeepelago.Locations.Patches;
using GraveyardKeepelago.Logic;
using GraveyardKeepelago.Progression;
using GraveyardKeepelago.Technologies;
using GraveyardKeepelago.Utilities;
using HarmonyLib;
using KaitoKid.ArchipelagoUtilities.Net.Client;
using UnityEngine;
using ILogger = KaitoKid.Utilities.Interfaces.ILogger;
using ReceivedItemManager = GraveyardKeepelago.Items.Receiving.APItemManager;


namespace GraveyardKeepelago
{
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    [BepInProcess("Graveyard Keeper.exe")]
    public class Plugin : BaseUnityPlugin
    {
        public static Plugin Instance;
        
        private ILogger _logger;
        private ConnectionLogger _connectionLogger;
        private Harmony _harmony;
        private Harmony _saveChecksHarmony;
        private GKArchipelagoClient _archipelago;
        private APItemManager _itemManager;
        private GameModificationsPatcher _gameModificationsPatcher;
        private GKLocationChecker _locationChecker;
        private LocationPatcher _locationsPatcher;
        private GKItemRegistry _registry;
        private PlayerActions _playerActions;
        private readonly ManualConnectionSession _manualConnection = new();
        private MainMenuConnectionWindow _connectionWindow;
        private ConfigEntry<string> _serverHost, _slotName, _password;
        private ConfigEntry<int> _serverPort;
        private bool _gameLogicPatched;
        private bool _hasStartedThisSave;
        private ItemNotificationHud _itemNotificationHud;
        private float _itemNotificationRetryAfter;
        private readonly ConnectionLossNotifications _connectionNotifications = new();
        private TechnologyRewardPreviews _treePreviewFeed;
        private JournalWindow _journalWindow;
        
        private ArchipelagoConnectionInfo APConnectionInfo { get; set; }
        
        /*public ArchipelagoStateDto State { get; set; }*/
        
        public bool IsInGame => _manualConnection.IsInGame;
        internal QuestFlowChecks QuestFlowChecks => _archipelago?.QuestFlowChecks;
        internal LocationTriggerService GetLocationTriggers(GameSave save) => _archipelago?.GetLocationTriggers(save);
        internal TechnologyGameChecks GetTechnologyChecks(GameSave save) => _archipelago?.GetTechnologyChecks(save);
        internal UnlockOwnership GetUnlockOwnership(GameSave save) => _archipelago?.GetUnlockOwnership(save);
        internal TechnologyRewardPreviews GetTechnologyPreviews(GameSave save) => _archipelago?.GetTechnologyPreviews(save);
        internal TechnologyRewardDialog RewardDialog { get; } = new();

        internal void RefreshRewardDialog(TechUnlockDialogGUI dialog, TechnologyRewardPreviews feed)
        {
            try { TechnologyRewardDialogView.Draw(dialog, RewardDialog, feed); }
            catch (Exception)
            {
                RewardDialog.Clear();
                _logger.LogWarning("AP reward dialog preview unavailable; native dialog actions are unchanged.");
            }
        }
        
        private void Awake()
        {
            try
            {
                // Plugin startup logic
                Logger.LogInfo($"Loading {PluginInfo.PLUGIN_GUID}...");
                Instance = this;

                _connectionLogger = new ConnectionLogger(new LogHandler(Logger));
                _logger = _connectionLogger;
                new DiagnosticLog(_logger.LogInfo).Runtime(Application.version);

                _harmony = new Harmony(PluginInfo.PLUGIN_NAME);
                try
                {
                    _harmony.CreateClassProcessor(typeof(ConsoleNoisePatch)).Patch();
                }
                catch (Exception ex)
                {
                    _logger.LogWarning($"Could not install the BepInEx console filter: {ex.Message}");
                }
                //_harmony.PatchAll();

                _archipelago = new GKArchipelagoClient(_logger, _harmony, OnItemReceived,
                    Path.Combine(Paths.ConfigPath, "GraveyardKeepelago", "Journal"));
                _journalWindow = new JournalWindow(_archipelago.Journal, _logger.LogWarning, _archipelago.CreateJournalComposer,
                    new JournalPreferences(Config));
                // Bind at graph startup, including graphs started before slot initialization.
                _saveChecksHarmony = new Harmony($"{PluginInfo.PLUGIN_GUID}.SaveChecks");
                _saveChecksHarmony.CreateClassProcessor(typeof(ProtectedMeleeHitPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(ProtectedProjectileHitPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(RemoveTrapMonstersOnDeathPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(ExcludeTrapMonstersFromSavePatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(PermanentBuffTimerPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(CharacterBuffTimerPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(JournalTypingPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(JournalCompletionKeyPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(JournalCompletionEventPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(JournalHistoryInputPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(QuestFlowPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(ExistingSaveStartupPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(NewSaveStartupPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(SaveSlotListShowPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(SaveSlotListSelectPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(SaveSlotListHoverPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(SaveSlotListOutPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(LoadedSaveChecksPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(ClearSaveChecksPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(StopPlayingSaveChecksPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(BuyTechnologyCheckPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(UnlockTechnologyCheckPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(CampfireResearchPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(RecipeBookUseCheckPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(RecipeBookDialogCheckPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TechnologyTreeDrawScope)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TechnologyTreeVisibleRewardsPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TechnologyTreeRewardDataPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TechnologyTreeRewardTooltipPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TechnologyRewardDialogPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TechnologyRewardItemListPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(RewardPreviewIconAspectPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TechnologyBuffIconPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TechnologyNpcIconPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TrapQualityBadgePatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(FinishedCraftCheckPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(UnlockCraftCheckPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(OwnedCraftLockPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(OwnedWorkAccessPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(OwnedPerkUnlockPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(MorgueAccessPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TutorialBedAccessPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(CollectWorldItemCheckPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(MoveWorldItemCheckPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(MoveWorldItemToBagCheckPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(PreserveReceivedItemProvenancePatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(NativeFormKeyboardFocusPatch)).Patch();
                _saveChecksHarmony.CreateClassProcessor(typeof(TextInputShortcutPatch)).Patch();
                BindConnectionConfig();
                _connectionWindow = new MainMenuConnectionWindow(
                    GetConfiguredConnectionSettings(), ConnectFromMainMenu, DisconnectFromMainMenu,
                    () => _archipelago.IsConnected, () => IsInGame,
                    _logger.LogError, _logger.LogInfo, ReconnectFromMenu);
                
                //DumpUtils.DumpAllFlowScripts(_logger);
                //return;

                BasePatch.Initialize(_logger);
                GameModificationsEarlyPatcher.Initialize(_logger, _harmony, _archipelago);
                KeyDispatcher.Initialize(_logger);
                
                var playerActions = new PlayerActions(_logger);
                _playerActions = playerActions;
                PlayerUtilities.Initialize(playerActions);
                LocationHandler.Initialize(_logger, _archipelago);

                _logger.LogInfo($"{PluginInfo.PLUGIN_NAME} loaded!");
            }
            catch (Exception ex)
            {
                Logger.LogError($"Plugin Awake failed: {ex}");
            }
        }

        private void Update()
        {
            NativeTrapMonsters.Update();
            KeyDispatcher.Update();
            if (IsInGame && (!_manualConnection.IsCurrentSave(MainGame.me?.save) ||
                (_hasStartedThisSave && !MainGame.game_started && GUIElements.me?.main_menu?.is_shown == true)))
                ClearSaveChecks();
            if (IsInGame && MainGame.game_started) _hasStartedThisSave = true;
            _connectionWindow?.Update();
            _archipelago?.UpdateSaveChecks();
            _archipelago?.UpdateJournal();
            _journalWindow?.Update();
            UpdateItemNotifications();
            UpdateTechnologyPreviews();
            CampfireResearchPatch.UpdatePrompt();
            if (!IsInGame) return;
            if (IsGameReadyForGoals())
                _archipelago?.UpdateGoalCompletion(Time.unscaledTime);
            UpdateReceivedItems();
            UpdatePendingTraps();
        }

        private void UpdatePendingTraps()
        {
            var runner = _archipelago?.PendingTraps;
            if (runner == null) return; // The unversioned path keeps its existing behavior.
            var receiver = _archipelago.ItemPackets;
            var manager = _archipelago.ReceivedItems;
            runner.Update(Time.unscaledTime, () =>
                ReferenceEquals(runner, _archipelago.PendingTraps) &&
                _archipelago.IsCurrentItemSave(receiver, manager) &&
                !manager.HasPendingGrant && IsGameReadyForTraps());
        }

        private void UpdateItemNotifications()
        {
            var save = MainGame.me?.save;
            var boundSave = IsInGame && _manualConnection.IsCurrentSave(save) && _archipelago?.IsSaveBound(save) == true
                ? save : null;
            _connectionNotifications.Observe(boundSave, _archipelago?.IsConnected == true);
            var receipts = boundSave != null ? _archipelago.ReceivedItems?.Notifications : null;
            var notices = _connectionNotifications.Queue;
            var feed = notices.PendingCount > 0 || notices.Visible.Count > 0 ? notices : receipts;
            var gui = GUIElements.me;
            var canShow = MainGame.game_started && !LoadingGUI.is_shown && !GUIElements.gui_is_initializing &&
                gui != null && gui.gameObject.activeInHierarchy && gui.hud?.day_label != null &&
                gui.main_menu?.is_shown != true;
            if (feed == null || feed.PendingCount == 0 && feed.Visible.Count == 0 ||
                !canShow || Time.unscaledTime < _itemNotificationRetryAfter)
            {
                _itemNotificationHud?.Hide();
                return;
            }
            try
            {
                if (_itemNotificationHud?.IsCurrent != true)
                {
                    _itemNotificationHud?.Dispose();
                    _itemNotificationHud = new ItemNotificationHud();
                }
                _itemNotificationHud.Draw(feed.Visible, Time.unscaledDeltaTime);
                feed.Update(Time.unscaledDeltaTime, true);
            }
            catch (Exception ex)
            {
                _itemNotificationHud?.Dispose();
                _itemNotificationHud = null;
                _itemNotificationRetryAfter = Time.unscaledTime + 5f;
                _logger.LogWarning($"AP receipt HUD unavailable. Retrying: {ex.Message}");
            }
        }

        private void UpdateTechnologyPreviews()
        {
            var gui = GUIElements.me;
            var showTree = gui?.tech_tree?.is_shown == true;
            var showDialog = gui?.tech_dialog?.is_shown == true && RewardDialog.IsTracked;
            if (!showDialog) RewardDialog.Clear();
            if (!IsInGame || !showTree && !showDialog) return;
            try
            {
                var feed = GetTechnologyPreviews(MainGame.me?.save);
                var refresh = !ReferenceEquals(_treePreviewFeed, feed) || showDialog && RewardDialog.NeedsRefresh(feed);
                if (!ReferenceEquals(_treePreviewFeed, feed))
                {
                    TechnologyBuffIconPatch.RestoreAll();
                    TechnologyNpcIconPatch.RestoreAll();
                    TrapQualityBadgePatch.RestoreAll();
                }
                _treePreviewFeed = feed;
                if (feed?.Update(Time.unscaledTime) == true) refresh = true;
                if (!refresh) return;
                if (showTree)
                {
                    foreach (var item in gui.tech_tree.GetComponentsInChildren<TechTreeGUIItem>(true))
                    {
                        if (item.tech == null) continue;
                        item.GetComponent<Tooltip>()?.ClearData();
                        item.Draw(item.tech);
                    }
                    TooltipsManager.Redraw();
                }
                if (showDialog) RefreshRewardDialog(gui.tech_dialog, feed);
            }
            catch (Exception) { _logger.LogWarning("AP technology reward preview could not be refreshed."); }
        }

        private static bool IsGameReadyForGoals()
        {
            // Finishing the portal starts a cutscene that disables player input.
            // Goals need a loaded world, but must still report during that cutscene.
            var game = MainGame.me;
            var gui = GUIElements.me;
            return MainGame.game_started && !MainGame.game_starting && !MainGame.disable_all_game &&
                !MainGame.paused && game?.save != null && game.world_root != null && game.player != null &&
                gui != null && !GUIElements.gui_is_initializing && !LoadingGUI.is_shown &&
                (gui.main_menu == null || !gui.main_menu.is_shown);
        }

        private static bool IsGameReadyForTraps()
        {
            if (!IsGameReadyForItems(false) || MainGame.game_starting || MainGame.disable_all_game)
                return false;
            var character = MainGame.me.player_char;
            if (!character.control_enabled || !character.can_be_locally_controlled ||
                character.player_controlled_by_script || !BaseGUI.all_guis_closed)
                return false;
            var gui = GUIElements.me;
            return !gui.speech_bubble.gameObject.activeInHierarchy &&
                !gui.multi_answer.gameObject.activeInHierarchy && !gui.corner_talk.is_shown &&
                !SpeechBubbleGUI.all.Values.Any(bubble => bubble != null && bubble.gameObject.activeInHierarchy) &&
                !gui.cinematic_text.is_shown && !CameraTools.cinematics.IsPlaying &&
                CameraTools.letterbox.Amount <= 0;
        }

        private void UpdateReceivedItems()
        {
            var receiver = _archipelago?.ItemPackets;
            var manager = _archipelago?.ReceivedItems;
            if (receiver == null || manager == null)
                return;

            var history = receiver.History;
            var now = Time.unscaledTime;
            if (manager.HasWork(history, now))
                ProcessReceivedItems(receiver, manager, history, now);
        }

        private void ProcessReceivedItems(ItemPacketReceiver receiver, ReceivedItemManager manager,
            IReadOnlyList<NetworkItem> history, float now)
        {
            var grants = _archipelago.ItemGrantContext;
            manager.Update(history, now, CanApplyNextItem, receiver.GetItemName, grants.Apply, _logger.LogError);

            bool CanApplyNextItem()
            {
                if (!ReferenceEquals(receiver.History, history) || !_archipelago.IsCurrentItemSave(receiver, manager))
                    return false;

                return IsGameReadyForItems(manager.HasPendingGrant);
            }
        }

        private static bool IsGameReadyForItems(bool grantInProgress)
        {
            if (!MainGame.game_started || MainGame.paused)
                return false;

            var player = MainGame.me?.player;
            if (player == null || player.is_dead || player.hp <= 0)
                return false;

            var gui = GUIElements.me;
            if (gui == null || GUIElements.gui_is_initializing || LoadingGUI.is_shown)
                return false;
            if (gui.main_menu != null && gui.main_menu.is_shown)
                return false;

            // A running grant can finish its own cutscene while player input is disabled.
            return grantInProgress || (MainGame.me.player_char != null && GS.IsPlayerEnable());
        }

        private void ResetArchipelago()
        {
            ClearSaveChecks();
            _manualConnection.Clear();
            _archipelago?.DisconnectPermanently();
            
            _harmony?.UnpatchSelf();
            _locationsPatcher?.CleanEvents();
            _gameModificationsPatcher?.CleanEvents();
            _gameLogicPatched = false;
        }

        private void OnDestroy()
        {
            NativeTrapMonsters.RemoveAll();
            _journalWindow?.Dispose();
            _connectionWindow?.Dispose();
            ResetArchipelago();
            _saveChecksHarmony?.UnpatchSelf();
        }

        public void EnterGame()
        {
            var save = MainGame.me?.save;
            if (_manualConnection.IsCurrentSave(save)) return;
            try
            {
                _manualConnection.TryEnterSave(save, _archipelago.IsConnected, InitializeAfterConnection);
            }
            catch (Exception)
            {
                ClearSaveChecks();
                _manualConnection.Clear();
                _archipelago.DisconnectPermanently();
                _logger.LogError("Cannot activate Archipelago for this save. Check the slot contract and save identity before connecting again.");
            }
        }

        private void BindConnectionConfig()
        {
            const string section = "Archipelago";
            _serverHost = Config.Bind(section, "ServerHost", string.Empty, "Archipelago server hostname or IP address.");
            _serverPort = Config.Bind(section, "ServerPort", 38281, "Archipelago server port.");
            _slotName = Config.Bind(section, "SlotName", string.Empty, "Slot name used when the multiworld was generated.");
            _password = Config.Bind(section, "Password", string.Empty, "Optional room password. Stored as plain text in the local BepInEx configuration.");
        }

        private ConnectionSettings GetConfiguredConnectionSettings()
            => new(_serverHost.Value, _serverPort.Value, _slotName.Value, _password.Value, false);

        private void SaveConnectionSettings(ConnectionSettings settings)
        {
            _serverHost.Value = settings.Host;
            _serverPort.Value = settings.Port;
            _slotName.Value = settings.SlotName;
            _password.Value = settings.Password;
            Config.Save();
        }

        private bool ConnectFromMainMenu(ConnectionSettings settings, out string message)
        {
            if (IsInGame || MainGame.game_started || MainGame.game_starting)
            {
                message = "Connect from the title screen before loading an AP save.";
                return false;
            }
            if (!settings.TryCreateConnectionInfo(out var connectionInfo, out message)) return false;
            if (_archipelago.IsConnected)
            {
                message = "Disconnect before changing the server or slot.";
                return false;
            }
            _manualConnection.Clear();
            _connectionLogger.Protect(settings);
            try
            {
                SaveConnectionSettings(settings);
                APConnectionInfo = connectionInfo;
                var result = _archipelago.ConnectToMultiworld(connectionInfo);
                if (!result.Success)
                {
                    _archipelago.DisconnectPermanently();
                    APConnectionInfo = null;
                    message = _connectionLogger.ReportMenuFailure(result.Message);
                    return false;
                }
                _manualConnection.ConnectedFromMenu();
                message = "Connected. Load the matching Archipelago save.";
                return true;
            }
            catch (Exception ex)
            {
                _archipelago.DisconnectPermanently();
                APConnectionInfo = null;
                message = "Connection failed. Check the settings and server, then try again.";
                _logger.LogError($"{message} {ex.Message}");
                return false;
            }
        }

        private bool DisconnectFromMainMenu(out string message)
        {
            if (IsInGame || MainGame.game_started || MainGame.game_starting)
            {
                message = "Leave the save before changing the connection.";
                return false;
            }
            ClearSaveChecks();
            _manualConnection.Clear();
            _archipelago.DisconnectPermanently();
            APConnectionInfo = null;
            message = "Disconnected";
            return true;
        }

        private bool ReconnectFromMenu(out string message)
        {
            message = "Reconnection failed. Check the server and try again.";
            if (!IsInGame || !_manualConnection.IsCurrentSave(MainGame.me?.save)) return false;
            try
            {
                if (!_archipelago.MakeSureConnected(0)) return false;
                // Reuse current receiver validation, including native DLC checks on this game thread.
                _archipelago.UpdateSaveChecks();
                if (!_archipelago.IsConnected || !_archipelago.IsSaveBound(MainGame.me?.save) ||
                    !_archipelago.IsCurrentItemSave(_archipelago.ItemPackets, _archipelago.ReceivedItems)) return false;
                message = "Connected. Pending checks, items and goals will be synchronized.";
                return true;
            }
            catch (Exception)
            {
                _archipelago.DisconnectPermanently();
                return false;
            }
        }

        private void InitializeAfterConnection()
        {
            BindSaveChecks();
            if (!_archipelago.IsSaveBound(MainGame.me?.save))
                throw new InvalidDataException("The active save could not be bound to the authenticated session.");

            var registry = new GKItemRegistry();
            var factory = new GKItemFactory(_playerActions);
            factory.BuildAll(registry);
            _registry = registry;

            _locationChecker = new GKLocationChecker(_logger, _archipelago/*, State.LocationsChecked*/);
            _gameModificationsPatcher = new GameModificationsPatcher(_logger, _harmony, _archipelago, _locationChecker,
                registry/*, State*/);

            var trapExecutor = new TrapExecutor(_logger, _archipelago); 

            _itemManager = new APItemManager(_logger, _harmony, _archipelago, _locationChecker, registry, trapExecutor/*, State.ItemsReceived*/);
            
            _locationsPatcher = new LocationPatcher(_logger, _harmony, _archipelago, _locationChecker, registry);
            if (!_gameLogicPatched) _gameModificationsPatcher.PatchAllGameLogic();
            if (!_gameLogicPatched && !_archipelago.SlotData.HasDataVersion)
                _locationsPatcher.ReplaceAllLocationsRewardsWithChecks();
            _gameLogicPatched = true;
        }

        internal SaveStartupGuard ConnectedSaveGuard() => _archipelago?.GetSaveStartupGuard();

        internal void RejectSaveStartup(string message)
        {
            ClearSaveChecks();
            _logger.LogWarning($"Save rejected: {message}");
            LoadingGUI.HideImmediate();
            LoadingGUI.ShowBlackBackground(false);
            GUIElements.me.saves.Hide();
            GUIElements.me.dialog.OpenOK(message, () => GUIElements.me.main_menu.Open());
        }

        internal void BindSaveChecks()
        {
            var save = MainGame.me?.save;
            // The new-game completion callback has already stored the binding before its first save.
            _archipelago?.BindSaveChecks(save, newSave: false);
        }

        internal void ClearSaveChecks()
        {
            TechnologyBuffIconPatch.RestoreAll();
            TechnologyNpcIconPatch.RestoreAll();
            TrapQualityBadgePatch.RestoreAll();
            _journalWindow?.Close();
            _treePreviewFeed = null;
            RewardDialog.Clear();
            _itemNotificationHud?.Dispose();
            _itemNotificationHud = null;
            _itemNotificationRetryAfter = 0;
            _connectionNotifications.Clear();
            _manualConnection.LeaveSave();
            _hasStartedThisSave = false;
            _archipelago?.ClearSaveChecks();
            _itemManager = null;
            _locationsPatcher?.CleanEvents();
            _gameModificationsPatcher?.CleanEvents();
        }

        private void OnItemReceived()
        {
            if (!IsInGame || _archipelago?.SlotData?.HasDataVersion != false)
                return;

            _itemManager.ReceiveAllNewItems();
        }
    }
}
