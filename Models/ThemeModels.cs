using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;

namespace TehranWidget.Models
{
    public sealed class FontOption
    {
        public string Id { get; init; } = "Roboto";
        public string DisplayName { get; init; } = "Roboto";
        public string FamilyChain { get; init; } = "Roboto, Segoe UI Variable Display, Segoe UI Variable Text, Segoe UI";
        public string ProbeFamily { get; init; } = "Roboto";
    }

    public static class FontCatalog
    {
        public static IReadOnlyList<FontOption> All { get; } = new List<FontOption>
        {
            new FontOption { Id = "Roboto", DisplayName = "Roboto", FamilyChain = "Roboto, Segoe UI Variable Display, Segoe UI Variable Text, Segoe UI", ProbeFamily = "Roboto" },
            new FontOption { Id = "SegoeVariable", DisplayName = "Segoe UI Variable", FamilyChain = "Segoe UI Variable Display, Segoe UI Variable Text, Segoe UI", ProbeFamily = "Segoe UI Variable Display" },
            new FontOption { Id = "Bahnschrift", DisplayName = "Bahnschrift", FamilyChain = "Bahnschrift, Segoe UI", ProbeFamily = "Bahnschrift" },
            new FontOption { Id = "SegoeUI", DisplayName = "Segoe UI (Classic)", FamilyChain = "Segoe UI", ProbeFamily = "Segoe UI" },
            new FontOption { Id = "Calibri", DisplayName = "Calibri", FamilyChain = "Calibri, Segoe UI", ProbeFamily = "Calibri" },
            new FontOption { Id = "Cascadia", DisplayName = "Cascadia Code", FamilyChain = "Cascadia Code, Cascadia Mono, Consolas, Segoe UI", ProbeFamily = "Cascadia Code" }
        };

        private static IReadOnlyList<FontOption>? _available;

        /// <summary>Fonts from the catalog that are installed on this PC (Roboto and Windows fallbacks are always included).</summary>
        public static IReadOnlyList<FontOption> Available
        {
            get
            {
                if (_available != null) return _available;
                HashSet<string> installed;
                try
                {
                    installed = new HashSet<string>(
                        Fonts.SystemFontFamilies.Select(f => f.Source),
                        StringComparer.OrdinalIgnoreCase);
                }
                catch
                {
                    installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                }

                _available = All
                    .Where(f => f.Id == "Roboto" || f.Id == "SegoeVariable" || f.Id == "SegoeUI" || installed.Contains(f.ProbeFamily))
                    .ToList();
                return _available;
            }
        }

        public static FontOption Resolve(string? id)
        {
            foreach (FontOption f in All)
            {
                if (string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase)) return f;
            }
            return All[0];
        }
    }

    public sealed class WidgetThemePalette
    {
        public string Id { get; init; } = "Obsidian";
        public string DisplayName { get; init; } = "Obsidian";
        public bool IsLight { get; init; }
        public double OpacityMultiplier { get; init; } = 1.0;

        public string BgTopHex { get; init; } = "#0D1526";
        public string BgBottomHex { get; init; } = "#070C17";
        public string BorderTopHex { get; init; } = "#44FFFFFF";
        public string BorderMidHex { get; init; } = "#1AFFFFFF";
        public string BorderBottomHex { get; init; } = "#0EFFFFFF";

        public string PrimaryTextHex { get; init; } = "#FFFFFF";
        public string SecondaryTextHex { get; init; } = "#DCE8FA";
        public string MutedTextHex { get; init; } = "#94A7C6";

        public string SubCardBgHex { get; init; } = "#14FFFFFF";
        public string SubCardBorderHex { get; init; } = "#22FFFFFF";
        public string DividerHex { get; init; } = "#1AFFFFFF";

        public string HeaderBtnBgHex { get; init; } = "#14FFFFFF";
        public string HeaderBtnBorderHex { get; init; } = "#22FFFFFF";
        public string HeaderBtnFgHex { get; init; } = "#B0C4DE";

        public string ForecastHoverBgHex { get; init; } = "#18FFFFFF";
        public string ForecastTrackBgHex { get; init; } = "#22FFFFFF";

        public string HighTempHex { get; init; } = "#FCA5A5";
        public string LowTempHex { get; init; } = "#7DD3FC";
        public string PrecipHex { get; init; } = "#38BDF8";

        public string DefaultAccentHex { get; init; } = "#38BDF8";
        public string DefaultAccentTextHex { get; init; } = "#7DD3FC";
        public string DefaultGlowPrimaryHex { get; init; } = "#38BDF8";
        public string DefaultGlowSecondaryHex { get; init; } = "#1D4ED8";

        public string SwatchTopHex { get; init; } = "#13203C";
        public string SwatchBottomHex { get; init; } = "#070C17";
    }

    public sealed class AccentPreset
    {
        public string Id { get; init; } = "Auto";
        public string Label { get; init; } = "Auto";
        public string SwatchHex { get; init; } = "#64748B";
        public string DarkTrackHex { get; init; } = "#38BDF8";
        public string DarkTextHex { get; init; } = "#7DD3FC";
        public string DarkStrongTextHex { get; init; } = "#BAE6FD";
        public string LightTrackHex { get; init; } = "#0284C7";
        public string LightTextHex { get; init; } = "#0369A1";
        public string LightStrongTextHex { get; init; } = "#075985";
        public string[] LegacyIds { get; init; } = Array.Empty<string>();
        public bool IsAuto => string.Equals(Id, "Auto", StringComparison.OrdinalIgnoreCase);
    }

    public readonly record struct ResolvedAccentColors(
        string TrackHex,
        string TextHex,
        string GlowHex);

    public static class ThemeCatalog
    {
        /// <summary>
        /// 12 distinct themes organized into 3 balanced rows of 4:
        /// Row 1: Dark & Glass (Obsidian, Graphite, Deep Ocean, Clear Glass)
        /// Row 2: Rich Colored Jewel Tones (Forest Pine, Royal Plum, Espresso Gold, Velvet Wine)
        /// Row 3: Light & Pastel (Arctic Ice, Warm Paper, Sage Botanical, Soft Lilac)
        /// </summary>
        public static IReadOnlyList<WidgetThemePalette> Themes { get; } = new List<WidgetThemePalette>
        {
            // --- Row 1: Dark & Glass ---
            new WidgetThemePalette
            {
                Id = "Obsidian",
                DisplayName = "Obsidian",
                BgTopHex = "#0D1526",
                BgBottomHex = "#070C17",
                DefaultAccentHex = "#38BDF8",
                DefaultAccentTextHex = "#7DD3FC",
                DefaultGlowPrimaryHex = "#38BDF8",
                DefaultGlowSecondaryHex = "#1D4ED8",
                SwatchTopHex = "#15233F",
                SwatchBottomHex = "#070C17"
            },
            new WidgetThemePalette
            {
                Id = "NordicSlate",
                DisplayName = "Graphite",
                BgTopHex = "#2D3748",
                BgBottomHex = "#1C2431",
                BorderTopHex = "#4CFFFFFF",
                SecondaryTextHex = "#E2E8F0",
                MutedTextHex = "#A3B4C9",
                SubCardBgHex = "#16FFFFFF",
                SubCardBorderHex = "#26FFFFFF",
                DefaultAccentHex = "#60A5FA",
                DefaultAccentTextHex = "#93C5FD",
                DefaultGlowPrimaryHex = "#60A5FA",
                DefaultGlowSecondaryHex = "#334155",
                SwatchTopHex = "#3A465C",
                SwatchBottomHex = "#1E2634"
            },
            new WidgetThemePalette
            {
                Id = "DeepOcean",
                DisplayName = "Deep Ocean",
                BgTopHex = "#10376B",
                BgBottomHex = "#082044",
                BorderTopHex = "#527DD3FC",
                SecondaryTextHex = "#E0F2FE",
                MutedTextHex = "#93C0E8",
                SubCardBgHex = "#18FFFFFF",
                SubCardBorderHex = "#28FFFFFF",
                LowTempHex = "#7DD3FC",
                DefaultAccentHex = "#22D3EE",
                DefaultAccentTextHex = "#67E8F9",
                DefaultGlowPrimaryHex = "#0EA5E9",
                DefaultGlowSecondaryHex = "#1D4ED8",
                SwatchTopHex = "#174B8F",
                SwatchBottomHex = "#09234A"
            },
            new WidgetThemePalette
            {
                Id = "PureClear",
                DisplayName = "Clear Glass",
                OpacityMultiplier = 0.52,
                BgTopHex = "#0B1324",
                BgBottomHex = "#060B16",
                BorderTopHex = "#5AFFFFFF",
                BorderMidHex = "#2AFFFFFF",
                BorderBottomHex = "#18FFFFFF",
                SubCardBgHex = "#1AFFFFFF",
                SubCardBorderHex = "#2AFFFFFF",
                DefaultAccentHex = "#38BDF8",
                DefaultAccentTextHex = "#7DD3FC",
                DefaultGlowPrimaryHex = "#38BDF8",
                DefaultGlowSecondaryHex = "#1E3A8A",
                SwatchTopHex = "#233554",
                SwatchBottomHex = "#111A2E"
            },

            // --- Row 2: Rich Colored Jewel Tones ---
            new WidgetThemePalette
            {
                Id = "Emerald",
                DisplayName = "Forest Pine",
                BgTopHex = "#104A3B",
                BgBottomHex = "#082E24",
                BorderTopHex = "#506EE7B7",
                SecondaryTextHex = "#D1FAE5",
                MutedTextHex = "#8ECAB6",
                SubCardBgHex = "#16FFFFFF",
                SubCardBorderHex = "#28FFFFFF",
                HighTempHex = "#FCA5A5",
                LowTempHex = "#6EE7B7",
                PrecipHex = "#34D399",
                DefaultAccentHex = "#10B981",
                DefaultAccentTextHex = "#6EE7B7",
                DefaultGlowPrimaryHex = "#10B981",
                DefaultGlowSecondaryHex = "#065F46",
                SwatchTopHex = "#15634F",
                SwatchBottomHex = "#093328"
            },
            new WidgetThemePalette
            {
                Id = "Amethyst",
                DisplayName = "Royal Plum",
                BgTopHex = "#341C66",
                BgBottomHex = "#1E0F3F",
                BorderTopHex = "#50C4B5FD",
                SecondaryTextHex = "#EDE9FE",
                MutedTextHex = "#BAA6E6",
                SubCardBgHex = "#16FFFFFF",
                SubCardBorderHex = "#28FFFFFF",
                HighTempHex = "#F9A8D4",
                LowTempHex = "#C4B5FD",
                PrecipHex = "#C084FC",
                DefaultAccentHex = "#A855F7",
                DefaultAccentTextHex = "#D8B4FE",
                DefaultGlowPrimaryHex = "#A855F7",
                DefaultGlowSecondaryHex = "#6D28D9",
                SwatchTopHex = "#47258A",
                SwatchBottomHex = "#211047"
            },
            new WidgetThemePalette
            {
                Id = "Amber",
                DisplayName = "Copper",
                BgTopHex = "#4C2714",
                BgBottomHex = "#2B150A",
                BorderTopHex = "#50FCD34D",
                SecondaryTextHex = "#FEF3C7",
                MutedTextHex = "#D9B796",
                SubCardBgHex = "#16FFFFFF",
                SubCardBorderHex = "#28FFFFFF",
                HighTempHex = "#FDBA74",
                LowTempHex = "#FDE68A",
                PrecipHex = "#FBBF24",
                DefaultAccentHex = "#F59E0B",
                DefaultAccentTextHex = "#FCD34D",
                DefaultGlowPrimaryHex = "#F59E0B",
                DefaultGlowSecondaryHex = "#B45309",
                SwatchTopHex = "#66341B",
                SwatchBottomHex = "#30170B"
            },
            new WidgetThemePalette
            {
                Id = "Rose",
                DisplayName = "Velvet Wine",
                BgTopHex = "#521832",
                BgBottomHex = "#2E0D1C",
                BorderTopHex = "#50FDA4AF",
                SecondaryTextHex = "#FFE4E6",
                MutedTextHex = "#DCA0B8",
                SubCardBgHex = "#16FFFFFF",
                SubCardBorderHex = "#28FFFFFF",
                HighTempHex = "#FDA4AF",
                LowTempHex = "#FBCFE8",
                PrecipHex = "#FB7185",
                DefaultAccentHex = "#F43F5E",
                DefaultAccentTextHex = "#FDA4AF",
                DefaultGlowPrimaryHex = "#F43F5E",
                DefaultGlowSecondaryHex = "#9F1239",
                SwatchTopHex = "#6E2043",
                SwatchBottomHex = "#360E20"
            },

            // --- Row 3: Light, Paper & Pastel ---
            new WidgetThemePalette
            {
                Id = "FrostedLight",
                DisplayName = "Arctic Ice",
                IsLight = true,
                BgTopHex = "#F4F8FD",
                BgBottomHex = "#E2ECF8",
                BorderTopHex = "#D8FFFFFF",
                BorderMidHex = "#88CBD5E1",
                BorderBottomHex = "#6694A3B8",
                PrimaryTextHex = "#0F172A",
                SecondaryTextHex = "#1E293B",
                MutedTextHex = "#475569",
                SubCardBgHex = "#84FFFFFF",
                SubCardBorderHex = "#66CBD5E1",
                DividerHex = "#240F172A",
                HeaderBtnBgHex = "#72FFFFFF",
                HeaderBtnBorderHex = "#5594A3B8",
                HeaderBtnFgHex = "#334155",
                ForecastHoverBgHex = "#78FFFFFF",
                ForecastTrackBgHex = "#240F172A",
                HighTempHex = "#DC2626",
                LowTempHex = "#0369A1",
                PrecipHex = "#0284C7",
                DefaultAccentHex = "#0284C7",
                DefaultAccentTextHex = "#0369A1",
                DefaultGlowPrimaryHex = "#38BDF8",
                DefaultGlowSecondaryHex = "#93C5FD",
                SwatchTopHex = "#F4F8FD",
                SwatchBottomHex = "#D8E6F7"
            },
            new WidgetThemePalette
            {
                Id = "WarmCream",
                DisplayName = "Warm Paper",
                IsLight = true,
                BgTopHex = "#FAF4E8",
                BgBottomHex = "#EFE3CE",
                BorderTopHex = "#D8FFFFFF",
                BorderMidHex = "#88D6C5AE",
                BorderBottomHex = "#66B8A387",
                PrimaryTextHex = "#231B14",
                SecondaryTextHex = "#3A2D22",
                MutedTextHex = "#6B5847",
                SubCardBgHex = "#88FFFDF9",
                SubCardBorderHex = "#66D6C5AE",
                DividerHex = "#24231B14",
                HeaderBtnBgHex = "#78FFFDF9",
                HeaderBtnBorderHex = "#55B8A387",
                HeaderBtnFgHex = "#4A3A2C",
                ForecastHoverBgHex = "#80FFFDF9",
                ForecastTrackBgHex = "#24231B14",
                HighTempHex = "#B91C1C",
                LowTempHex = "#0369A1",
                PrecipHex = "#B45309",
                DefaultAccentHex = "#B45309",
                DefaultAccentTextHex = "#92400E",
                DefaultGlowPrimaryHex = "#F59E0B",
                DefaultGlowSecondaryHex = "#FDE68A",
                SwatchTopHex = "#FAF4E8",
                SwatchBottomHex = "#EADBC2"
            },
            new WidgetThemePalette
            {
                Id = "SageMist",
                DisplayName = "Sage Mist",
                IsLight = true,
                BgTopHex = "#EAF6EF",
                BgBottomHex = "#D4EADF",
                BorderTopHex = "#D8FFFFFF",
                BorderMidHex = "#88A7D3BE",
                BorderBottomHex = "#667BB59A",
                PrimaryTextHex = "#0C291E",
                SecondaryTextHex = "#1A3F30",
                MutedTextHex = "#3E6B58",
                SubCardBgHex = "#84FFFFFF",
                SubCardBorderHex = "#66A7D3BE",
                DividerHex = "#240C291E",
                HeaderBtnBgHex = "#72FFFFFF",
                HeaderBtnBorderHex = "#557BB59A",
                HeaderBtnFgHex = "#1F4D3A",
                ForecastHoverBgHex = "#78FFFFFF",
                ForecastTrackBgHex = "#240C291E",
                HighTempHex = "#B91C1C",
                LowTempHex = "#0369A1",
                PrecipHex = "#047857",
                DefaultAccentHex = "#047857",
                DefaultAccentTextHex = "#065F46",
                DefaultGlowPrimaryHex = "#10B981",
                DefaultGlowSecondaryHex = "#6EE7B7",
                SwatchTopHex = "#EBF7F0",
                SwatchBottomHex = "#C8E6D6"
            },
            new WidgetThemePalette
            {
                Id = "LavenderCloud",
                DisplayName = "Soft Lilac",
                IsLight = true,
                BgTopHex = "#F3EFFD",
                BgBottomHex = "#E2D9F9",
                BorderTopHex = "#D8FFFFFF",
                BorderMidHex = "#88C4B5E8",
                BorderBottomHex = "#669E8ACF",
                PrimaryTextHex = "#1E1338",
                SecondaryTextHex = "#312257",
                MutedTextHex = "#5B4A80",
                SubCardBgHex = "#84FFFFFF",
                SubCardBorderHex = "#66C4B5E8",
                DividerHex = "#241E1338",
                HeaderBtnBgHex = "#72FFFFFF",
                HeaderBtnBorderHex = "#559E8ACF",
                HeaderBtnFgHex = "#3B2866",
                ForecastHoverBgHex = "#78FFFFFF",
                ForecastTrackBgHex = "#241E1338",
                HighTempHex = "#BE123C",
                LowTempHex = "#1D4ED8",
                PrecipHex = "#6D28D9",
                DefaultAccentHex = "#6D28D9",
                DefaultAccentTextHex = "#5B21B6",
                DefaultGlowPrimaryHex = "#8B5CF6",
                DefaultGlowSecondaryHex = "#C4B5FD",
                SwatchTopHex = "#F4F0FD",
                SwatchBottomHex = "#DDD2F7"
            }
        };

        /// <summary>
        /// Hand-tuned WCAG-AA/AAA accent presets with rich deep shades for Light themes
        /// and crisp luminous shades for Dark/Colored themes.
        /// </summary>
        public static IReadOnlyList<AccentPreset> AccentPresets { get; } = new List<AccentPreset>
        {
            new AccentPreset
            {
                Id = "Auto",
                Label = "Auto (Theme Default)",
                SwatchHex = "#64748B"
            },
            new AccentPreset
            {
                Id = "#0EA5E9",
                Label = "Ocean Blue",
                SwatchHex = "#0EA5E9",
                DarkTrackHex = "#38BDF8",
                DarkTextHex = "#7DD3FC",
                DarkStrongTextHex = "#BAE6FD",
                LightTrackHex = "#0284C7",
                LightTextHex = "#0369A1",
                LightStrongTextHex = "#075985",
                LegacyIds = new[] { "#38BDF8" }
            },
            new AccentPreset
            {
                Id = "#059669",
                Label = "Forest Emerald",
                SwatchHex = "#059669",
                DarkTrackHex = "#10B981",
                DarkTextHex = "#34D399",
                DarkStrongTextHex = "#6EE7B7",
                LightTrackHex = "#047857",
                LightTextHex = "#065F46",
                LightStrongTextHex = "#064E3B",
                LegacyIds = new[] { "#34D399" }
            },
            new AccentPreset
            {
                Id = "#0D9488",
                Label = "Deep Teal",
                SwatchHex = "#0D9488",
                DarkTrackHex = "#14B8A6",
                DarkTextHex = "#5EEAD4",
                DarkStrongTextHex = "#99F6E4",
                LightTrackHex = "#0F766E",
                LightTextHex = "#115E59",
                LightStrongTextHex = "#134E4A"
            },
            new AccentPreset
            {
                Id = "#D97706",
                Label = "Rich Amber",
                SwatchHex = "#D97706",
                DarkTrackHex = "#F59E0B",
                DarkTextHex = "#FBBF24",
                DarkStrongTextHex = "#FDE68A",
                LightTrackHex = "#B45309",
                LightTextHex = "#92400E",
                LightStrongTextHex = "#78350F",
                LegacyIds = new[] { "#FBBF24" }
            },
            new AccentPreset
            {
                Id = "#7C3AED",
                Label = "Royal Violet",
                SwatchHex = "#7C3AED",
                DarkTrackHex = "#8B5CF6",
                DarkTextHex = "#C4B5FD",
                DarkStrongTextHex = "#DDD6FE",
                LightTrackHex = "#6D28D9",
                LightTextHex = "#5B21B6",
                LightStrongTextHex = "#4C1D95",
                LegacyIds = new[] { "#A78BFA" }
            },
            new AccentPreset
            {
                Id = "#E11D48",
                Label = "Crimson Rose",
                SwatchHex = "#E11D48",
                DarkTrackHex = "#F43F5E",
                DarkTextHex = "#FDA4AF",
                DarkStrongTextHex = "#FECDD3",
                LightTrackHex = "#BE123C",
                LightTextHex = "#9F1239",
                LightStrongTextHex = "#881337",
                LegacyIds = new[] { "#FB7185" }
            },
            new AccentPreset
            {
                Id = "#EA580C",
                Label = "Burnt Coral",
                SwatchHex = "#EA580C",
                DarkTrackHex = "#F97316",
                DarkTextHex = "#FDBA74",
                DarkStrongTextHex = "#FED7AA",
                LightTrackHex = "#C2410C",
                LightTextHex = "#9A3412",
                LightStrongTextHex = "#7C2D12",
                LegacyIds = new[] { "#FB923C" }
            }
        };

        public static AccentPreset? FindAccentPreset(string? accentId)
        {
            if (string.IsNullOrWhiteSpace(accentId)) return AccentPresets[0];
            foreach (AccentPreset p in AccentPresets)
            {
                if (string.Equals(p.Id, accentId, StringComparison.OrdinalIgnoreCase)) return p;
                foreach (string legacy in p.LegacyIds)
                {
                    if (string.Equals(legacy, accentId, StringComparison.OrdinalIgnoreCase)) return p;
                }
            }
            return null;
        }

        public static ResolvedAccentColors ResolveAccent(WidgetThemePalette palette, string? accentId, bool strongContrast)
        {
            AccentPreset? preset = FindAccentPreset(accentId);
            if (preset == null || preset.IsAuto)
            {
                if (preset == null && !string.IsNullOrWhiteSpace(accentId) &&
                    !string.Equals(accentId, "Auto", StringComparison.OrdinalIgnoreCase))
                {
                    return new ResolvedAccentColors(accentId, accentId, accentId);
                }

                string textHex = palette.DefaultAccentTextHex;
                if (strongContrast && palette.IsLight)
                {
                    AccentPreset? match = FindAccentPreset(palette.DefaultAccentHex);
                    if (match != null && !match.IsAuto) textHex = match.LightStrongTextHex;
                }
                return new ResolvedAccentColors(palette.DefaultAccentHex, textHex, palette.DefaultAccentHex);
            }

            if (palette.IsLight)
            {
                return new ResolvedAccentColors(
                    preset.LightTrackHex,
                    strongContrast ? preset.LightStrongTextHex : preset.LightTextHex,
                    preset.SwatchHex);
            }

            return new ResolvedAccentColors(
                preset.DarkTrackHex,
                strongContrast ? preset.DarkStrongTextHex : preset.DarkTextHex,
                preset.DarkTrackHex);
        }

        public static WidgetThemePalette Resolve(string? id)
        {
            if (string.Equals(id, "Slate", StringComparison.OrdinalIgnoreCase))
            {
                id = "NordicSlate";
            }
            else if (string.Equals(id, "Minimal", StringComparison.OrdinalIgnoreCase))
            {
                id = "PureClear";
            }

            foreach (WidgetThemePalette theme in Themes)
            {
                if (string.Equals(theme.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return theme;
                }
            }
            return Themes[0];
        }
    }
}
