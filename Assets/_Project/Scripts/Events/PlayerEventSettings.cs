using UnityEngine;

namespace AntiqueTradingSimulator.Events
{
    /// <summary>
    /// What a Player event costs. Both rates are the price of one claimed antique as a share of what
    /// an average piece in the event's scope sells for, so prices follow the market.
    /// </summary>
    [CreateAssetMenu(fileName = "PlayerEventSettings", menuName = "AntiqueTradingSimulator/Player Event Settings")]
    public class PlayerEventSettings : ScriptableObject
    {
        /// <summary>Path under a Resources folder, without the extension.</summary>
        public const string ResourcePath = "PlayerEventSettings";

        [Header("Rates (per claimed antique, as a share of an average piece)")]
        [Tooltip("Events that raise supply for good: a finder's fee for first claim on the finds. Keep " +
                 "it at or above 1 / expected pieces, or the one-piece floor sets the price instead.")]
        [Min(0f)] public float SponsorRate = 0.70f;

        [Tooltip("Every other Player event: what a hired buyer charges per piece. 1 = the going rate.")]
        [Min(0f)] public float BuyUpRate = 1.00f;

        [Header("Repeat use")]
        [Tooltip("Added per Player event already scheduled or running on the same attribute value.")]
        [Min(0f)] public float RepeatSurcharge = 0.5f;

        [Header("Floor")]
        [Tooltip("Lowest price any Player event can have. The price is also never below one average " +
                 "piece of the event's scope.")]
        [Min(Core.Money.OneShilling)] public float MinFee = 1f;

        /// <summary>The rate an event pays per claimed antique.</summary>
        public float RateFor(bool isPatronage) => Mathf.Max(0f, isPatronage ? SponsorRate : BuyUpRate);

        private static PlayerEventSettings _cached;
        private static PlayerEventSettings _defaults;

        /// <summary>The asset from Resources, falling back to the values above until one exists.</summary>
        public static PlayerEventSettings Active
        {
            get
            {
                if (_cached != null) return _cached;

                _cached = Resources.Load<PlayerEventSettings>(ResourcePath);
                if (_cached != null) return _cached;

                if (_defaults == null) _defaults = CreateInstance<PlayerEventSettings>();
                return _defaults;
            }
        }

        /// <summary>Makes the instance assigned to EventManager the one everything reads.</summary>
        public static void SetActive(PlayerEventSettings settings)
        {
            if (settings != null) _cached = settings;
        }
    }
}
