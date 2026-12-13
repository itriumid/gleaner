using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace Itrium.Gleaner.Settings
{
    /// <summary>How a carcass's size is measured for the minimum-size settings.</summary>
    public enum SizeMeasure
    {
        /// <summary>The animal's body size, already stored on its race. Free.</summary>
        BodySize,

        /// <summary>The meat butchering would give. A game calculation, so Small.</summary>
        MeatYield,
    }

    /// <summary>
    /// Every setting, with its default. The game stores these in its own configuration folder,
    /// never in a save, so saves keep no trace of Gleaner.
    /// </summary>
    public class GleanerSettings : ModSettings
    {
        // Which carcasses Gleaner looks after at all (auto-allow and the alert both follow these).
        public bool wildAnimals = true;
        public bool colonyAnimals = false;
        public bool insects = false;
        public bool humanlikes = false;
        public bool otherCreatures = false;
        public List<string> ignoredSpecies = new List<string>();
        public SizeMeasure sizeMeasure = SizeMeasure.BodySize;
        public float minimumBodySize = 0f;
        public float minimumMeatYield = 0f;

        // Auto-allow.
        public bool autoAllow = true;
        public bool skipFogged = true;
        public bool onlyInsideArea = false;
        public string areaName = "Hunting grounds";
        public bool waitForPredators = true;
        public bool waitForHostiles = true;
        public int hostileRadius = 15;
        public bool requireReachable = true;
        public int recheckEveryRareTicks = 4;

        // The alert.
        public bool alert = true;
        public bool alertWildDeaths = true;
        public bool alertOurKills = true;
        public bool alertHostileLeftovers = true;
        public bool alertInWarmStorage = true;
        public bool alertColonyAnimals = false;
        public bool alertAlways = true;
        public int alertWithinHours = 24;
        public int urgentWithinHours = 12;
        public bool groupSpecies = true;
        public bool showReasons = true;
        public bool showMeatYield = false;
        public Color urgentColor = DefaultUrgentColor;
        public bool highPriorityWhenUrgent = false;
        public bool criticalStyleWhenUrgent = false;

        /// <summary>A soft amber, close to the game's own warning tones.</summary>
        public static readonly Color DefaultUrgentColor = new Color(0.85f, 0.55f, 0.1f);

        public override void ExposeData()
        {
            base.ExposeData();
            GleanerSettings defaults = new GleanerSettings();
            Scribe_Values.Look(ref wildAnimals, "wildAnimals", defaults.wildAnimals);
            Scribe_Values.Look(ref colonyAnimals, "colonyAnimals", defaults.colonyAnimals);
            Scribe_Values.Look(ref insects, "insects", defaults.insects);
            Scribe_Values.Look(ref humanlikes, "humanlikes", defaults.humanlikes);
            Scribe_Values.Look(ref otherCreatures, "otherCreatures", defaults.otherCreatures);
            Scribe_Collections.Look(ref ignoredSpecies, "ignoredSpecies", LookMode.Value);
            Scribe_Values.Look(ref sizeMeasure, "sizeMeasure", defaults.sizeMeasure);
            Scribe_Values.Look(ref minimumBodySize, "minimumBodySize", defaults.minimumBodySize);
            Scribe_Values.Look(ref minimumMeatYield, "minimumMeatYield", defaults.minimumMeatYield);

            Scribe_Values.Look(ref autoAllow, "autoAllow", defaults.autoAllow);
            Scribe_Values.Look(ref skipFogged, "skipFogged", defaults.skipFogged);
            Scribe_Values.Look(ref onlyInsideArea, "onlyInsideArea", defaults.onlyInsideArea);
            Scribe_Values.Look(ref areaName, "areaName", defaults.areaName);
            Scribe_Values.Look(ref waitForPredators, "waitForPredators", defaults.waitForPredators);
            Scribe_Values.Look(ref waitForHostiles, "waitForHostiles", defaults.waitForHostiles);
            Scribe_Values.Look(ref hostileRadius, "hostileRadius", defaults.hostileRadius);
            Scribe_Values.Look(ref requireReachable, "requireReachable", defaults.requireReachable);
            Scribe_Values.Look(ref recheckEveryRareTicks, "recheckEveryRareTicks", defaults.recheckEveryRareTicks);

            Scribe_Values.Look(ref alert, "alert", defaults.alert);
            Scribe_Values.Look(ref alertWildDeaths, "alertWildDeaths", defaults.alertWildDeaths);
            Scribe_Values.Look(ref alertOurKills, "alertOurKills", defaults.alertOurKills);
            Scribe_Values.Look(ref alertHostileLeftovers, "alertHostileLeftovers", defaults.alertHostileLeftovers);
            Scribe_Values.Look(ref alertInWarmStorage, "alertInWarmStorage", defaults.alertInWarmStorage);
            Scribe_Values.Look(ref alertColonyAnimals, "alertColonyAnimals", defaults.alertColonyAnimals);
            Scribe_Values.Look(ref alertAlways, "alertAlways", defaults.alertAlways);
            Scribe_Values.Look(ref alertWithinHours, "alertWithinHours", defaults.alertWithinHours);
            Scribe_Values.Look(ref urgentWithinHours, "urgentWithinHours", defaults.urgentWithinHours);
            Scribe_Values.Look(ref groupSpecies, "groupSpecies", defaults.groupSpecies);
            Scribe_Values.Look(ref showReasons, "showReasons", defaults.showReasons);
            Scribe_Values.Look(ref showMeatYield, "showMeatYield", defaults.showMeatYield);
            Scribe_Values.Look(ref urgentColor, "urgentColor", DefaultUrgentColor);
            Scribe_Values.Look(ref highPriorityWhenUrgent, "highPriorityWhenUrgent", defaults.highPriorityWhenUrgent);
            Scribe_Values.Look(ref criticalStyleWhenUrgent, "criticalStyleWhenUrgent", defaults.criticalStyleWhenUrgent);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                ignoredSpecies ??= new List<string>();
                areaName ??= defaults.areaName;
                hostileRadius = Mathf.Clamp(hostileRadius, 1, 50);
                recheckEveryRareTicks = Mathf.Clamp(recheckEveryRareTicks, 1, 20);
                urgentWithinHours = Mathf.Clamp(urgentWithinHours, 1, 60);
                alertWithinHours = Mathf.Clamp(alertWithinHours, 1, 60);
            }
        }

        /// <summary>Puts every setting back to its default.</summary>
        public void Reset()
        {
            GleanerSettings defaults = new GleanerSettings();
            foreach (System.Reflection.FieldInfo field in typeof(GleanerSettings).GetFields())
            {
                if (!field.IsStatic && !field.IsInitOnly)
                {
                    object value = field.GetValue(defaults);
                    field.SetValue(this, value is List<string> list ? new List<string>(list) : value);
                }
            }
        }
    }
}
