using System;
using System.Collections.Generic;
using GraveyardKeepelago.Logic;
using KaitoKid.ArchipelagoUtilities.Net.Client.ConnectionResults;
using KaitoKid.ArchipelagoUtilities.Net.Interfaces;
using KaitoKid.Utilities.Interfaces;

namespace GraveyardKeepelago.Archipelago
{
    public class SlotData : ISlotData
    {
        public const string DATA_VERSION_KEY = "graveyard_keeper_data_version";
        private const string MULTIWORLD_VERSION_KEY = "client_version";
        private const string GOAL_KEY = "goal";
        public const string DLC_STRANGER_SINS_KEY = "stranger_sins";
        public const string DLC_GAME_OF_CRONE_KEY = "game_of_crone";
        public const string DLC_BETTER_SAVE_SOUL_KEY = "better_save_soul";
        private static readonly string[] DLCKeys =
        {
            DLC_STRANGER_SINS_KEY, DLC_GAME_OF_CRONE_KEY, DLC_BETTER_SAVE_SOUL_KEY,
        };

        private readonly Dictionary<string, object> _slotDataFields;
        private readonly string _versionError;
        private readonly string _metadataError;
        private readonly string _dlcError;
        public string SlotName { get; }
        public Goal Goal { get; }
        public int GraveyardGoalRating { get; }
        internal string GoalValidationError { get; }
        public bool DeathLink => false; // Not serialized by the APWorld.
        public string Seed => null; // Save identity comes from the authenticated session.
        public string MultiworldVersion { get; }
        public DLCManager DLCs { get; }
        internal int DataVersion { get; }
        internal bool HasDataVersion => _slotDataFields.ContainsKey(DATA_VERSION_KEY);

        public SlotData(string slotName, Dictionary<string, object> slotDataFields, ILogger logger)
        {
            SlotName = slotName;
            // Do not let a caller mutate parsed settings or enable a fallback after validation.
            _slotDataFields = slotDataFields == null ? new() : new(slotDataFields, StringComparer.Ordinal);
            var embeddedVersion = SharedGameData.Read<SharedManifest>("manifest.json").DataVersion;
            if (!TryInteger(DATA_VERSION_KEY, 1, int.MaxValue, out var version))
                _versionError = $"Slot data requires integer {DATA_VERSION_KEY} from 1 through {int.MaxValue}.";
            else
            {
                DataVersion = version;
                if (version != embeddedVersion)
                    _versionError = $"Slot data version {version} does not match this client's embedded data version {embeddedVersion}.";
            }

            // APWorld package metadata is diagnostic, not the shared-data compatibility version.
            if (_slotDataFields.TryGetValue(MULTIWORLD_VERSION_KEY, out var metadata) &&
                metadata is string text && !string.IsNullOrWhiteSpace(text))
                MultiworldVersion = text;
            else
                _metadataError = $"Slot data requires a nonempty string {MULTIWORLD_VERSION_KEY} (APWorld package version).";

            if (!TryInteger(GOAL_KEY, 0, 1, out var goal))
                GoalValidationError = "Slot data requires an integer goal: 0 (Portal) or 1 (Graveyard).";
            else
            {
                Goal = (Goal)goal;
                if (Goal == Goal.Graveyard)
                {
                    if (!TryInteger("graveyard_goal_rating", 0, 2484, out var rating))
                        GoalValidationError = "Graveyard slots require an integer graveyard_goal_rating from 0 through 2484.";
                    else
                        GraveyardGoalRating = rating;
                }
            }

            var enabled = new List<string>();
            foreach (var key in DLCKeys)
            {
                if (!TryToggle(key, out var active))
                    _dlcError ??= $"Slot data requires {key} as a boolean or integer 0/1.";
                else if (active)
                    enabled.Add(key);
            }
            DLCs = new DLCManager(logger, enabled);
        }

        // Pure structural/contract validation, usable without enabling versioned gameplay.
        internal FailedConnectionResult GetSlotDataRejection()
            => Rejection(_versionError ?? _metadataError ?? _dlcError ?? GoalValidationError);

        internal FailedConnectionResult GetConnectionRejection(SlotData previous = null)
        {
            var invalid = GetSlotDataRejection();
            if (invalid != null) return invalid;
            if (previous != null && !HasSameRuntimeSettings(previous))
                return new FailedConnectionResult("The reconnected slot changed its goal, DLC settings or data version. Start a new connection with the matching save.");
            return GetDataVersionRejection();
        }

        public FailedConnectionResult GetDataVersionRejection()
        {
            if (_versionError != null) return new FailedConnectionResult(_versionError);
            // Matching embedded data does not yet enable the complete gameplay contract.
            return new FailedConnectionResult(
                $"This client cannot play slots with Graveyard Keeper data version {DataVersion}: " +
                "versioned gameplay remains disabled pending the remaining runtime audit and in-game validation.");
        }

        internal FailedConnectionResult GetGoalRejection() => Rejection(GoalValidationError);

        private bool HasSameRuntimeSettings(SlotData previous)
        {
            if (DataVersion != previous.DataVersion || Goal != previous.Goal ||
                (Goal == Goal.Graveyard && GraveyardGoalRating != previous.GraveyardGoalRating))
                return false;
            foreach (var key in DLCKeys)
                if (!TryToggle(key, out var current) || !previous.TryToggle(key, out var old) || current != old)
                    return false;
            return true;
        }

        private static FailedConnectionResult Rejection(string error)
            => error == null ? null : new FailedConnectionResult(error);

        private bool TryToggle(string key, out bool active)
        {
            active = false;
            if (_slotDataFields.TryGetValue(key, out var value) && value is bool boolean)
            {
                active = boolean;
                return true;
            }
            if (!TryInteger(key, 0, 1, out var integer)) return false;
            active = integer == 1;
            return true;
        }

        private bool TryInteger(string key, int minimum, int maximum, out int result)
        {
            result = 0;
            if (!_slotDataFields.TryGetValue(key, out var value)) return false;
            long number;
            switch (value)
            {
                case int integer: number = integer; break;
                case long integer: number = integer; break;
                default: return false;
            }
            if (number < minimum || number > maximum) return false;
            result = (int)number;
            return true;
        }
    }
}
