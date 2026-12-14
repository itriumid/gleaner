using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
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
        private const float Padding = 10f;
        private const float ResetButtonWidth = 160f;

        /// <summary>Every setting the window shows, for sizing the explanation at the bottom.</summary>
        private static readonly string[] AllSettings =
        {
            "WildAnimals", "ColonyAnimals", "Insects", "Humanlikes", "OtherCreatures", "SizeMeasure",
            "MinimumMeatYield", "MinimumBodySize", "IgnoredSpecies", "AutoAllow", "SkipFogged",
            "OnlyInsideArea", "AreaName", "WaitForPredators", "WaitForHostiles", "HostileRadius",
            "RequireReachable", "RecheckEveryRareTicks", "Alert", "AlertWildDeaths", "AlertOurKills",
            "AlertHostileLeftovers", "AlertInWarmStorage", "AlertColonyAnimals", "AlertAlways",
            "AlertWithinHours", "UrgentWithinHours", "GroupSpecies", "ShowReasons", "ShowMeatYield",
            "UrgentColor", "HighPriorityWhenUrgent", "CriticalStyleWhenUrgent", "NotifyWith", "Letters",
            "LetterLargeCarcass", "LetterMinimumBodySize", "LetterValuableParts", "LetterSpecies",
            "LetterEveryCarcassWithoutAlert", "HideLetteredFromAlert", "LetterCauseOfDeath", "RemoveLetterWhenGone",
            "Messages", "MessageWhen", "MessageSkipOurKills", "MessageKeepInHistory", "GroupWithinHours",
            "CountLostToRot",
        };

        private static GleanerSettings settings;

        private Vector2 scrollPosition;
        private float viewHeight = 600f;
        private string speciesSearch = string.Empty;
        private string letterSpeciesSearch = string.Empty;

        // The setting under the mouse this frame, explained at the bottom of the window.
        private string pointedAt;

        // The explanation's height fits the longest one, so the panel doesn't jump while the mouse
        // moves; measured again only when the window's width changes.
        private float explanationWidth = -1f;
        private float explanationHeight;
        private Vector2 explanationScroll;

        // The settings' share of the window, kept for the in-game tests' screen size checks.
        private float settingsHeight;

        /// <summary>The open tab. Public so the in-game tests can open each one.</summary>
        public static SettingsTab Tab { get; set; } = SettingsTab.Carcasses;

        public GleanerMod(ModContentPack content) : base(content)
        {
            settings = GetSettings<GleanerSettings>();

            // The game creates mod classes before it reads any definitions, so the patch is in
            // place before corpse types are generated. One postfix, run only while loading.
            new Harmony(content.PackageId).Patch(
                AccessTools.Method(typeof(DefGenerator), nameof(DefGenerator.GenerateImpliedDefs_PreResolve)),
                postfix: new HarmonyMethod(typeof(CarcassComponentInstaller), nameof(CarcassComponentInstaller.AfterImpliedDefinitions)));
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

        /// <summary>
        /// Tabs at the top, the open tab's settings in the middle, and at the bottom an explanation
        /// of the setting under the mouse: what it does, when it runs, its cost, and what happens
        /// when it's off. No tooltips, so nothing covers the settings.
        /// </summary>
        public override void DoSettingsWindowContents(Rect inRect)
        {
            GleanerSettings current = Settings;
            pointedAt = null;

            if (Widgets.ButtonText(new Rect(inRect.xMax - ResetButtonWidth, inRect.y, ResetButtonWidth, TabDrawer.TabHeight - 2f), "Gleaner.Settings.Reset".Translate()))
            {
                current.Reset();
                speciesSearch = string.Empty;
                letterSpeciesSearch = string.Empty;
            }

            float textWidth = inRect.width - 2f * Padding;
            if (textWidth != explanationWidth)
            {
                explanationWidth = textWidth;
                explanationHeight = Text.CalcHeight(Hint(), textWidth);
                foreach (string setting in AllSettings)
                {
                    explanationHeight = Mathf.Max(explanationHeight, Text.CalcHeight(Explanation(setting), textWidth));
                }

                explanationHeight += 2f * Padding;
            }

            // On a screen too small for the window, the explanation gives way first: at most a third
            // of the height, scrolling if it must, so the settings keep most of the room.
            float explanationShown = Mathf.Min(explanationHeight, inRect.height / 3f);
            Rect explanationRect = new Rect(inRect.x, inRect.yMax - explanationShown, inRect.width, explanationShown);
            Rect settingsRect = new Rect(inRect.x, inRect.y + TabDrawer.TabHeight, inRect.width, explanationRect.y - Padding - inRect.y - TabDrawer.TabHeight);

            settingsHeight = settingsRect.height;
            Widgets.DrawMenuSection(settingsRect);
            TabDrawer.DrawTabs(settingsRect, new List<TabRecord>
            {
                new TabRecord("Gleaner.Section.Carcasses".Translate(), () => Open(SettingsTab.Carcasses), Tab == SettingsTab.Carcasses),
                new TabRecord("Gleaner.Section.AutoAllow".Translate(), () => Open(SettingsTab.AutoAllow), Tab == SettingsTab.AutoAllow),
                new TabRecord("Gleaner.Section.Alert".Translate(), () => Open(SettingsTab.Alert), Tab == SettingsTab.Alert),
                new TabRecord("Gleaner.Section.Notifications".Translate(), () => Open(SettingsTab.Notifications), Tab == SettingsTab.Notifications),
                new TabRecord("Gleaner.Section.Statistics".Translate(), () => Open(SettingsTab.Statistics), Tab == SettingsTab.Statistics),
            });

            Rect scrollRect = settingsRect.ContractedBy(Padding);
            Rect viewRect = new Rect(0f, 0f, scrollRect.width - 20f, Mathf.Max(viewHeight, scrollRect.height));
            Widgets.BeginScrollView(scrollRect, ref scrollPosition, viewRect);
            Listing_Standard listing = new Listing_Standard();
            // Unbounded height: a listing that runs past its rect wraps into a second column,
            // which would put the last settings out of sight instead of scrolling to them.
            listing.Begin(new Rect(0f, 0f, viewRect.width, float.MaxValue));
            switch (Tab)
            {
                case SettingsTab.Carcasses:
                    DrawCarcasses(listing, current);
                    break;
                case SettingsTab.AutoAllow:
                    DrawAutoAllow(listing, current);
                    break;
                case SettingsTab.Notifications:
                    DrawNotifications(listing, current);
                    break;
                case SettingsTab.Statistics:
                    DrawStatistics(listing, current);
                    break;
                default:
                    DrawAlert(listing, current);
                    break;
            }

            listing.End();
            viewHeight = listing.CurHeight + Padding;
            Widgets.EndScrollView();

            Widgets.DrawMenuSection(explanationRect);
            string explanation = pointedAt != null ? Explanation(pointedAt) : Hint();
            if (explanationShown < explanationHeight)
            {
                Widgets.LabelScrollable(explanationRect.ContractedBy(Padding), explanation, ref explanationScroll);
            }
            else
            {
                Widgets.Label(explanationRect.ContractedBy(Padding), explanation);
            }
        }

        private void Open(SettingsTab tab)
        {
            Tab = tab;
            scrollPosition = Vector2.zero;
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
            float top = listing.CurHeight;
            if (listing.ButtonTextLabeledPct(Key("SizeMeasure", "Label"), Key("SizeMeasure", byMeat ? "MeatYield" : "BodySize"), 0.6f))
            {
                current.sizeMeasure = byMeat ? SizeMeasure.BodySize : SizeMeasure.MeatYield;
            }

            Track(listing, "SizeMeasure", top);
            top = listing.CurHeight;
            if (byMeat)
            {
                current.minimumMeatYield = Mathf.Round(listing.SliderLabeled(Key("MinimumMeatYield", "Label") + ": " + current.minimumMeatYield, current.minimumMeatYield, 0f, 200f, 0.6f) / 5f) * 5f;
                Track(listing, "MinimumMeatYield", top);
            }
            else
            {
                current.minimumBodySize = Mathf.Round(listing.SliderLabeled(Key("MinimumBodySize", "Label") + ": " + current.minimumBodySize.ToString("0.0#"), current.minimumBodySize, 0f, 3f, 0.6f) * 20f) / 20f;
                Track(listing, "MinimumBodySize", top);
            }

            listing.Gap(6f);
            speciesSearch = DrawSpeciesList(listing, "IgnoredSpecies", current.ignoredSpecies, speciesSearch, "Gleaner.Settings.FindSpecies", "Gleaner.Settings.Ignore");
        }

        /// <summary>
        /// A list of species with a search box to add more. The whole list, its search and its
        /// matches are explained as one setting. Returns the search text.
        /// </summary>
        private string DrawSpeciesList(Listing_Standard listing, string setting, List<string> species, string search, string findKey, string addKey)
        {
            float top = listing.CurHeight;
            listing.Label(Key(setting, "Label"));
            for (int i = 0; i < species.Count; i++)
            {
                string defName = species[i];
                ThingDef race = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
                string label = race != null ? race.LabelCap.ToString() : defName;
                if (listing.ButtonTextLabeledPct("    " + label, "Gleaner.Settings.Remove".Translate(), 0.75f))
                {
                    species.RemoveAt(i);
                    break;
                }
            }

            Rect searchRow = listing.GetRect(Text.LineHeight);
            Widgets.Label(searchRow.LeftPart(0.4f), findKey.Translate());
            search = Widgets.TextField(searchRow.RightPart(0.6f), search);
            listing.Gap(RowGap);
            if (search.Length < 2)
            {
                Track(listing, setting, top);
                return search;
            }

            // Only while the player types in the search box: a filter over the game's races.
            string typed = search;
            IEnumerable<ThingDef> matches = DefDatabase<ThingDef>.AllDefsListForReading
                .Where(def => def.race != null && def.race.IsFlesh && !species.Contains(def.defName)
                    && def.label != null && def.label.IndexOf(typed, System.StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(def => def.label)
                .Take(MaximumSpeciesMatches);
            foreach (ThingDef match in matches)
            {
                if (listing.ButtonTextLabeledPct("    " + match.LabelCap, addKey.Translate(), 0.75f))
                {
                    species.Add(match.defName);
                    break;
                }
            }

            Track(listing, setting, top);
            return search;
        }

        private void DrawAutoAllow(Listing_Standard listing, GleanerSettings current)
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
                float top = listing.CurHeight;
                Rect row = listing.GetRect(Text.LineHeight);
                Widgets.Label(row.LeftPart(0.6f), "    " + Key("AreaName", "Label"));
                current.areaName = Widgets.TextField(row.RightPart(0.4f), current.areaName, 40);
                Track(listing, "AreaName", top);
                listing.Gap(RowGap);
            }

            Check(listing, "WaitForPredators", ref current.waitForPredators);
            Check(listing, "WaitForHostiles", ref current.waitForHostiles);
            if (current.waitForHostiles)
            {
                current.hostileRadius = Mathf.RoundToInt(Slider(listing, "HostileRadius", "    " + Key("HostileRadius", "Label") + ": " + current.hostileRadius, current.hostileRadius, 1f, 50f));
            }

            Check(listing, "RequireReachable", ref current.requireReachable);
            current.recheckEveryRareTicks = Mathf.RoundToInt(Slider(listing, "RecheckEveryRareTicks", Key("RecheckEveryRareTicks", "Label") + ": " + (current.recheckEveryRareTicks * GenTicks.TickRareInterval).TicksToSeconds().ToString("0.#"), current.recheckEveryRareTicks, 1f, 20f));
        }

        private void DrawAlert(Listing_Standard listing, GleanerSettings current)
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
                current.alertWithinHours = Mathf.RoundToInt(Slider(listing, "AlertWithinHours", "    " + Key("AlertWithinHours", "Label") + ": " + current.alertWithinHours, current.alertWithinHours, 1f, 60f));
            }

            current.urgentWithinHours = Mathf.RoundToInt(Slider(listing, "UrgentWithinHours", Key("UrgentWithinHours", "Label") + ": " + current.urgentWithinHours, current.urgentWithinHours, 1f, 60f));
            listing.Gap(6f);

            Check(listing, "GroupSpecies", ref current.groupSpecies);
            Check(listing, "ShowReasons", ref current.showReasons);
            Check(listing, "ShowMeatYield", ref current.showMeatYield);
            listing.Gap(6f);

            float colorTop = listing.CurHeight;
            Rect colorRow = listing.GetRect(Text.LineHeight + 4f);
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

            Track(listing, "UrgentColor", colorTop);
            listing.Gap(RowGap);
            Check(listing, "HighPriorityWhenUrgent", ref current.highPriorityWhenUrgent);
            Check(listing, "CriticalStyleWhenUrgent", ref current.criticalStyleWhenUrgent);
        }

        private void DrawNotifications(Listing_Standard listing, GleanerSettings current)
        {
            // The choice sets the alert's switch and the letters' switch; the Alert tab shares the first.
            float top = listing.CurHeight;
            if (listing.ButtonTextLabeledPct(Key("NotifyWith", "Label"), Key("NotifyWith", NotifyWith(current)), 0.6f))
            {
                Find.WindowStack.Add(new FloatMenu(new List<FloatMenuOption>
                {
                    new FloatMenuOption(Key("NotifyWith", "AlertOnly"), () => { current.alert = true; current.letters = false; }),
                    new FloatMenuOption(Key("NotifyWith", "LettersOnly"), () => { current.alert = false; current.letters = true; }),
                    new FloatMenuOption(Key("NotifyWith", "AlertAndLetters"), () => { current.alert = true; current.letters = true; }),
                    new FloatMenuOption(Key("NotifyWith", "Nothing"), () => { current.alert = false; current.letters = false; }),
                }));
            }

            Track(listing, "NotifyWith", top);
            listing.Gap(6f);

            if (current.letters)
            {
                top = listing.CurHeight;
                listing.Label(Key("Letters", "Label").Colorize(ColoredText.TipSectionTitleColor));
                Track(listing, "Letters", top);
                if (!current.alert)
                {
                    Check(listing, "LetterEveryCarcassWithoutAlert", ref current.letterEveryCarcassWithoutAlert, indented: true);
                }

                if (current.alert || !current.letterEveryCarcassWithoutAlert)
                {
                    Check(listing, "LetterLargeCarcass", ref current.letterLargeCarcass, indented: true);
                    if (current.letterLargeCarcass)
                    {
                        current.letterMinimumBodySize = Mathf.Round(Slider(listing, "LetterMinimumBodySize", "        " + Key("LetterMinimumBodySize", "Label") + ": " + current.letterMinimumBodySize.ToString("0.0#"), current.letterMinimumBodySize, 0.5f, 6f) * 10f) / 10f;
                    }

                    Check(listing, "LetterValuableParts", ref current.letterValuableParts, indented: true);
                    letterSpeciesSearch = DrawSpeciesList(listing, "LetterSpecies", current.letterSpecies, letterSpeciesSearch, "Gleaner.Settings.FindSpeciesForLetters", "Gleaner.Settings.Add");
                }

                if (current.alert)
                {
                    Check(listing, "HideLetteredFromAlert", ref current.hideLetteredFromAlert, indented: true);
                }

                Check(listing, "LetterCauseOfDeath", ref current.letterCauseOfDeath, indented: true);
                Check(listing, "RemoveLetterWhenGone", ref current.removeLetterWhenGone, indented: true);
                listing.Gap(6f);
            }

            Check(listing, "Messages", ref current.messages);
            if (current.messages)
            {
                top = listing.CurHeight;
                if (listing.ButtonTextLabeledPct("    " + Key("MessageWhen", "Label"), Key("MessageWhen", current.messageWhen.ToString()), 0.6f))
                {
                    current.messageWhen = (MessageWhen)(((int)current.messageWhen + 1) % 3);
                }

                Track(listing, "MessageWhen", top);
                listing.Gap(RowGap);
                Check(listing, "MessageSkipOurKills", ref current.messageSkipOurKills, indented: true);
                Check(listing, "MessageKeepInHistory", ref current.messageKeepInHistory, indented: true);
            }

            if (current.messages || current.letters)
            {
                listing.Gap(6f);
                current.groupWithinHours = Mathf.RoundToInt(Slider(listing, "GroupWithinHours", Key("GroupWithinHours", "Label") + ": " + current.groupWithinHours, current.groupWithinHours, 0f, 24f));
            }
        }

        private static string NotifyWith(GleanerSettings current)
        {
            if (current.alert)
            {
                return current.letters ? "AlertAndLetters" : "AlertOnly";
            }

            return current.letters ? "LettersOnly" : "Nothing";
        }

        private void DrawStatistics(Listing_Standard listing, GleanerSettings current)
        {
            Check(listing, "CountLostToRot", ref current.countLostToRot);
            if (current.countLostToRot && Current.Game != null)
            {
                listing.Label("    " + "Gleaner.Alert.LostToRot".Translate(Notifications.NotificationCenter.LostToRot.Named("COUNT")));
            }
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

        private void Check(Listing_Standard listing, string setting, ref bool value, bool indented = false)
        {
            float top = listing.CurHeight;
            listing.CheckboxLabeled((indented ? "    " : string.Empty) + Key(setting, "Label"), ref value);
            Track(listing, setting, top);
            listing.Gap(RowGap);
        }

        private float Slider(Listing_Standard listing, string setting, string label, float value, float min, float max)
        {
            float top = listing.CurHeight;
            float result = listing.SliderLabeled(label, value, min, max, 0.6f);
            Track(listing, setting, top);
            return result;
        }

        /// <summary>
        /// Marks the rows drawn since <paramref name="top"/> as one setting's: highlighted under the
        /// mouse, and explained at the bottom of the window.
        /// </summary>
        private void Track(Listing_Standard listing, string setting, float top)
        {
            Rect rows = new Rect(0f, top, listing.ColumnWidth, listing.CurHeight - top);
            if (Mouse.IsOver(rows))
            {
                Widgets.DrawHighlight(rows);
                pointedAt = setting;
            }
        }

        private static string Key(string setting, string part)
        {
            return ("Gleaner.Setting." + setting + "." + part).Translate();
        }

        /// <summary>What the window says while nothing is pointed at: how to read it, and the cost levels.</summary>
        private static string Hint()
        {
            return "Gleaner.Settings.PointAtASetting".Translate() + "\n\n" + "Gleaner.Settings.CostLegend".Translate();
        }

        /// <summary>The four parts every setting explains: what it does, when it runs, its cost, and what happens when it is off.</summary>
        public static string Explanation(string setting)
        {
            return Key(setting, "Label").Colorize(ColoredText.TipSectionTitleColor) + "\n" + Key(setting, "Does")
                + "\n\n" + "Gleaner.Tip.Runs".Translate(Key(setting, "Runs"))
                + "\n" + "Gleaner.Tip.Cost".Translate(Key(setting, "Cost"))
                + "\n" + "Gleaner.Tip.Off".Translate(Key(setting, "Off"));
        }
    }
}
