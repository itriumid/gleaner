using System.Collections.Generic;
using System.Linq;
using Itrium.Gleaner.Detection;
using RimWorld;
using UnityEngine;
using Verse;

namespace Itrium.Gleaner.Settings
{
    /// <summary>
    /// The mod's entry point and its settings window. Drawing the window costs nothing during
    /// play: the game only calls it while the window is open.
    /// </summary>
    public class GleanerMod : Mod
    {
        private const float RowGap = 2f;
        private const int MaximumSpeciesMatches = 8;

        private static GleanerSettings settings;

        private static readonly bool[] expanded = { true, true, true };
        private Vector2 scrollPosition;
        private float viewHeight = 1200f;
        private string speciesSearch = string.Empty;

        public GleanerMod(ModContentPack content) : base(content)
        {
            settings = GetSettings<GleanerSettings>();
        }

        /// <summary>The live settings. Outside a loaded game (the in-game tests), a default set.</summary>
        public static GleanerSettings Settings => settings ??= new GleanerSettings();

        public override string SettingsCategory()
        {
            return "Gleaner.Settings.Category".Translate();
        }

        public override void WriteSettings()
        {
            base.WriteSettings();

            // A carcass the old settings left out may count now, and the other way round: look at
            // every carcass again on its next rare tick. Once per closing of the window.
            if (Current.Game == null)
            {
                return;
            }

            foreach (Map map in Find.Maps)
            {
                IReadOnlyList<CarcassComponent> tracked = CarcassTracker.For(map).TrackedCarcasses;
                for (int i = 0; i < tracked.Count; i++)
                {
                    tracked[i].Reconsider();
                }
            }
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            GleanerSettings current = Settings;
            Rect viewRect = new Rect(0f, 0f, inRect.width - 20f, viewHeight);
            Widgets.BeginScrollView(inRect, ref scrollPosition, viewRect);
            Listing_Standard listing = new Listing_Standard();
            listing.Begin(viewRect);

            listing.Label("Gleaner.Settings.CostLegend".Translate());
            if (listing.ButtonText("Gleaner.Settings.Reset".Translate(), widthPct: 0.3f))
            {
                current.Reset();
                speciesSearch = string.Empty;
            }

            listing.GapLine();

            if (Section(listing, 0, "Gleaner.Section.Carcasses"))
            {
                DrawCarcasses(listing, current);
            }

            if (Section(listing, 1, "Gleaner.Section.AutoAllow"))
            {
                DrawAutoAllow(listing, current);
            }

            if (Section(listing, 2, "Gleaner.Section.Alert"))
            {
                DrawAlert(listing, current);
            }

            listing.End();
            viewHeight = listing.CurHeight + 20f;
            Widgets.EndScrollView();
        }

        private void DrawCarcasses(Listing_Standard listing, GleanerSettings current)
        {
            Check(listing, "WildAnimals", ref current.wildAnimals);
            Check(listing, "ColonyAnimals", ref current.colonyAnimals);
            Check(listing, "Insects", ref current.insects);
            Check(listing, "Humanlikes", ref current.humanlikes);
            Check(listing, "OtherCreatures", ref current.otherCreatures);
            listing.Gap(6f);

            bool byMeat = current.sizeMeasure == SizeMeasure.MeatYield;
            if (listing.ButtonTextLabeledPct(Key("SizeMeasure", "Label"), Key("SizeMeasure", byMeat ? "MeatYield" : "BodySize"), 0.6f, tooltip: Tip("SizeMeasure")))
            {
                current.sizeMeasure = byMeat ? SizeMeasure.BodySize : SizeMeasure.MeatYield;
            }

            if (byMeat)
            {
                current.minimumMeatYield = Mathf.Round(listing.SliderLabeled(Key("MinimumMeatYield", "Label") + ": " + current.minimumMeatYield, current.minimumMeatYield, 0f, 200f, 0.6f, Tip("MinimumMeatYield")) / 5f) * 5f;
            }
            else
            {
                current.minimumBodySize = Mathf.Round(listing.SliderLabeled(Key("MinimumBodySize", "Label") + ": " + current.minimumBodySize.ToString("0.0#"), current.minimumBodySize, 0f, 3f, 0.6f, Tip("MinimumBodySize")) * 20f) / 20f;
            }

            listing.Gap(6f);
            DrawIgnoredSpecies(listing, current);
        }

        private void DrawIgnoredSpecies(Listing_Standard listing, GleanerSettings current)
        {
            listing.Label(Key("IgnoredSpecies", "Label"), tipSignal: new TipSignal(Tip("IgnoredSpecies")));
            for (int i = 0; i < current.ignoredSpecies.Count; i++)
            {
                string defName = current.ignoredSpecies[i];
                ThingDef race = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                string label = race != null ? race.LabelCap.ToString() : defName;
                if (listing.ButtonTextLabeledPct("    " + label, "Gleaner.Settings.Remove".Translate(), 0.75f))
                {
                    current.ignoredSpecies.RemoveAt(i);
                    break;
                }
            }

            Rect searchRow = listing.GetRect(Text.LineHeight);
            Widgets.Label(searchRow.LeftPart(0.4f), "Gleaner.Settings.FindSpecies".Translate());
            speciesSearch = Widgets.TextField(searchRow.RightPart(0.6f), speciesSearch);
            listing.Gap(RowGap);
            if (speciesSearch.Length < 2)
            {
                return;
            }

            // Only while the player types in the search box: a filter over the game's races.
            IEnumerable<ThingDef> matches = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(def => def.race != null && def.race.IsFlesh && !current.ignoredSpecies.Contains(def.defName)
                    && def.label != null && def.label.IndexOf(speciesSearch, System.StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(def => def.label)
                .Take(MaximumSpeciesMatches);
            foreach (ThingDef match in matches)
            {
                if (listing.ButtonTextLabeledPct("    " + match.LabelCap, "Gleaner.Settings.Ignore".Translate(), 0.75f))
                {
                    current.ignoredSpecies.Add(match.defName);
                    break;
                }
            }
        }

        private static void DrawAutoAllow(Listing_Standard listing, GleanerSettings current)
        {
            Check(listing, "AutoAllow", ref current.autoAllow);
            if (!current.autoAllow)
            {
                return;
            }

            Check(listing, "SkipFogged", ref current.skipFogged);
            Check(listing, "OnlyInsideArea", ref current.onlyInsideArea);
            if (current.onlyInsideArea)
            {
                Rect row = listing.GetRect(Text.LineHeight);
                TooltipHandler.TipRegion(row, Tip("AreaName"));
                Widgets.Label(row.LeftPart(0.6f), "    " + Key("AreaName", "Label"));
                current.areaName = Widgets.TextField(row.RightPart(0.4f), current.areaName, 40);
                listing.Gap(RowGap);
            }

            Check(listing, "WaitForPredators", ref current.waitForPredators);
            Check(listing, "WaitForHostiles", ref current.waitForHostiles);
            if (current.waitForHostiles)
            {
                current.hostileRadius = Mathf.RoundToInt(listing.SliderLabeled("    " + Key("HostileRadius", "Label") + ": " + current.hostileRadius, current.hostileRadius, 1f, 50f, 0.6f, Tip("HostileRadius")));
            }

            Check(listing, "RequireReachable", ref current.requireReachable);
            current.recheckEveryRareTicks = Mathf.RoundToInt(listing.SliderLabeled(Key("RecheckEveryRareTicks", "Label") + ": " + ((current.recheckEveryRareTicks * GenTicks.TickRareInterval).TicksToSeconds().ToString("0.#")), current.recheckEveryRareTicks, 1f, 20f, 0.6f, Tip("RecheckEveryRareTicks")));
        }

        private static void DrawAlert(Listing_Standard listing, GleanerSettings current)
        {
            Check(listing, "Alert", ref current.alert);
            if (!current.alert)
            {
                return;
            }

            Check(listing, "AlertWildDeaths", ref current.alertWildDeaths);
            Check(listing, "AlertOurKills", ref current.alertOurKills);
            Check(listing, "AlertHostileLeftovers", ref current.alertHostileLeftovers);
            Check(listing, "AlertInWarmStorage", ref current.alertInWarmStorage);
            Check(listing, "AlertColonyAnimals", ref current.alertColonyAnimals);
            listing.Gap(6f);

            Check(listing, "AlertAlways", ref current.alertAlways);
            if (!current.alertAlways)
            {
                current.alertWithinHours = Mathf.RoundToInt(listing.SliderLabeled("    " + Key("AlertWithinHours", "Label") + ": " + current.alertWithinHours, current.alertWithinHours, 1f, 60f, 0.6f, Tip("AlertWithinHours")));
            }

            current.urgentWithinHours = Mathf.RoundToInt(listing.SliderLabeled(Key("UrgentWithinHours", "Label") + ": " + current.urgentWithinHours, current.urgentWithinHours, 1f, 60f, 0.6f, Tip("UrgentWithinHours")));
            listing.Gap(6f);

            Check(listing, "GroupSpecies", ref current.groupSpecies);
            Check(listing, "ShowReasons", ref current.showReasons);
            Check(listing, "ShowMeatYield", ref current.showMeatYield);
            listing.Gap(6f);

            Rect colorRow = listing.GetRect(Text.LineHeight + 4f);
            TooltipHandler.TipRegion(colorRow, Tip("UrgentColor"));
            Widgets.Label(colorRow.LeftPart(0.6f), Key("UrgentColor", "Label"));
            Rect swatch = new Rect(colorRow.x + colorRow.width * 0.6f, colorRow.y + 2f, 40f, colorRow.height - 4f);
            Widgets.DrawBoxSolid(swatch, current.urgentColor);
            Rect change = new Rect(swatch.xMax + 8f, colorRow.y, 100f, colorRow.height);
            if (Widgets.ButtonText(change, "Gleaner.Settings.Change".Translate()))
            {
                Find.WindowStack.Add(new Dialog_ChooseColor(Key("UrgentColor", "Label"), current.urgentColor, UrgentColors(), chosen => current.urgentColor = chosen));
            }

            Rect reset = new Rect(change.xMax + 8f, colorRow.y, 140f, colorRow.height);
            if (Widgets.ButtonText(reset, "Gleaner.Settings.GameDefault".Translate()))
            {
                current.urgentColor = GleanerSettings.DefaultUrgentColor;
            }

            listing.Gap(RowGap);
            Check(listing, "HighPriorityWhenUrgent", ref current.highPriorityWhenUrgent);
            Check(listing, "CriticalStyleWhenUrgent", ref current.criticalStyleWhenUrgent);
        }

        private static List<Color> UrgentColors()
        {
            return new List<Color>
            {
                GleanerSettings.DefaultUrgentColor,
                new Color(0.9f, 0.75f, 0.2f),
                new Color(0.8f, 0.35f, 0.15f),
                new Color(0.75f, 0.2f, 0.2f),
                new Color(0.6f, 0.3f, 0.6f),
                new Color(0.25f, 0.45f, 0.75f),
                new Color(0.25f, 0.6f, 0.4f),
                new Color(0.996f, 0.749f, 0.792f),
            };
        }

        /// <summary>A section header the player can click to collapse its section.</summary>
        private static bool Section(Listing_Standard listing, int index, string key)
        {
            listing.Gap(6f);
            Rect row = listing.GetRect(30f);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(row.x + 28f, row.y, row.width - 28f, row.height), key.Translate());
            Text.Font = GameFont.Small;
            GUI.DrawTexture(new Rect(row.x, row.y + 5f, 20f, 20f), expanded[index] ? TexButton.Collapse : TexButton.Reveal);
            if (Widgets.ButtonInvisible(row))
            {
                expanded[index] = !expanded[index];
            }

            listing.Gap(4f);
            return expanded[index];
        }

        private static void Check(Listing_Standard listing, string setting, ref bool value)
        {
            listing.CheckboxLabeled(Key(setting, "Label"), ref value, Tip(setting));
            listing.Gap(RowGap);
        }

        private static string Key(string setting, string part)
        {
            return ("Gleaner.Setting." + setting + "." + part).Translate();
        }

        /// <summary>The four-part tooltip every setting has: what it does, when it runs, its cost, and what happens when it is off.</summary>
        private static string Tip(string setting)
        {
            return Key(setting, "Label").Colorize(ColoredText.TipSectionTitleColor) + "\n" + Key(setting, "Does")
                + "\n\n" + "Gleaner.Tip.Runs".Translate(Key(setting, "Runs"))
                + "\n" + "Gleaner.Tip.Cost".Translate(Key(setting, "Cost"))
                + "\n" + "Gleaner.Tip.Off".Translate(Key(setting, "Off"));
        }
    }
}
