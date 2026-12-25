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

        public string BgTopHex { get; init; } = "#0B1324";
        public string BgBottomHex { get; init; } = "#060B16";
        public string BorderTopHex { get; init; } = "#44FFFFFF";
        public string BorderMidHex { get; init; } = "#16FFFFFF";
        public string BorderBottomHex { get; init; } = "#0BFFFFFF";

        public string PrimaryTextHex { get; init; } = "#FFFFFF";
        public string SecondaryTextHex { get; init; } = "#DCE8FA";
        public string MutedTextHex { get; init; } = "#8A9EBD";

        public string SubCardBgHex { get; init; } = "#12FFFFFF";
        public string SubCardBorderHex { get; init; } = "#1EFFFFFF";
        public string DividerHex { get; init; } = "#16FFFFFF";

        public string HeaderBtnBgHex { get; init; } = "#10FFFFFF";
        public string HeaderBtnBorderHex { get; init; } = "#18FFFFFF";
        public string HeaderBtnFgHex { get; init; } = "#9CB0CE";

        public string ForecastHoverBgHex { get; init; } = "#14FFFFFF";
        public string ForecastTrackBgHex { get; init; } = "#1EFFFFFF";

        public string HighTempHex { get; init; } = "#FCA5A5";
        public string LowTempHex { get; init; } = "#7DD3FC";
        public string PrecipHex { get; init; } = "#38BDF8";

        public string DefaultAccentHex { get; init; } = "#38BDF8";
        public string DefaultGlowPrimaryHex { get; init; } = "#38BDF8";
        public string DefaultGlowSecondaryHex { get; init; } = "#1D4ED8";

        public string SwatchTopHex { get; init; } = "#111C33";
        public string SwatchBottomHex { get; init; } = "#070C18";
    }

    public sealed class AccentPreset
    {
        public string Id { get; init; } = "Auto";
        public string Label { get; init; } = "Auto";
        public string SwatchHex { get; init; } = "#38BDF8";
        public bool IsAuto => string.Equals(Id, "Auto", StringComparison.OrdinalIgnoreCase);
    }

    public static class ThemeCatalog
    {
        public static IReadOnlyList<WidgetThemePalette> Themes { get; } = new List<WidgetThemePalette>
        {
            new WidgetThemePalette
            {
                Id = "Obsidian",
                DisplayName = "Obsidian",
                BgTopHex = "#0B1324",
                BgBottomHex = "#060B16",
                DefaultAccentHex = "#38BDF8",
                DefaultGlowPrimaryHex = "#38BDF8",
                DefaultGlowSecondaryHex = "#1D4ED8",
                SwatchTopHex = "#13203C",
                SwatchBottomHex = "#060B16"
            },
            new WidgetThemePalette
            {
                Id = "Amethyst",
                DisplayName = "Amethyst",
                BgTopHex = "#150E2C",
                BgBottomHex = "#090617",
                SecondaryTextHex = "#E9D5FF",
                MutedTextHex = "#9F8EC7",
                HighTempHex = "#F9A8D4",
                LowTempHex = "#C4B5FD",
                PrecipHex = "#A78BFA",
                DefaultAccentHex = "#A78BFA",
                DefaultGlowPrimaryHex = "#A78BFA",
                DefaultGlowSecondaryHex = "#6D28D9",
                SwatchTopHex = "#24174A",
                SwatchBottomHex = "#0A0619"
            },
            new WidgetThemePalette
            {
                Id = "Emerald",
                DisplayName = "Emerald",
                BgTopHex = "#071F1B",
                BgBottomHex = "#041110",
                SecondaryTextHex = "#D1FAE5",
                MutedTextHex = "#7BB3A4",
                LowTempHex = "#6EE7B7",
                PrecipHex = "#34D399",
                DefaultAccentHex = "#34D399",
                DefaultGlowPrimaryHex = "#10B981",
                DefaultGlowSecondaryHex = "#047857",
                SwatchTopHex = "#0D352E",
                SwatchBottomHex = "#051412"
            },
            new WidgetThemePalette
            {
                Id = "Amber",
                DisplayName = "Warm Amber",
                BgTopHex = "#1F150D",
                BgBottomHex = "#100B07",
                SecondaryTextHex = "#FEF3C7",
                MutedTextHex = "#B79E85",
                HighTempHex = "#FDBA74",
                LowTempHex = "#FDE68A",
                PrecipHex = "#FBBF24",
                DefaultAccentHex = "#FBBF24",
                DefaultGlowPrimaryHex = "#F59E0B",
                DefaultGlowSecondaryHex = "#B45309",
                SwatchTopHex = "#362314",
                SwatchBottomHex = "#120C07"
            },
            new WidgetThemePalette
            {
                Id = "Rose",
                DisplayName = "Rose Velvet",
                BgTopHex = "#230F1D",
                BgBottomHex = "#12070F",
                SecondaryTextHex = "#FFE4E6",
                MutedTextHex = "#BC8EA6",
                HighTempHex = "#FDA4AF",
                LowTempHex = "#FBCFE8",
                PrecipHex = "#FB7185",
                DefaultAccentHex = "#FB7185",
                DefaultGlowPrimaryHex = "#F43F5E",
                DefaultGlowSecondaryHex = "#9D174D",
                SwatchTopHex = "#3A1830",
                SwatchBottomHex = "#140811"
            },
            new WidgetThemePalette
            {
                Id = "FrostedLight",
                DisplayName = "Frosted Light",
                IsLight = true,
                BgTopHex = "#F3F7FC",
                BgBottomHex = "#E4ECF7",
                BorderTopHex = "#CCFFFFFF",
                BorderMidHex = "#88CBD5E1",
                BorderBottomHex = "#6694A3B8",
                PrimaryTextHex = "#0F172A",
                SecondaryTextHex = "#1E293B",
                MutedTextHex = "#475569",
                SubCardBgHex = "#78FFFFFF",
                SubCardBorderHex = "#55CBD5E1",
                DividerHex = "#240F172A",
                HeaderBtnBgHex = "#68FFFFFF",
                HeaderBtnBorderHex = "#4494A3B8",
                HeaderBtnFgHex = "#334155",
                ForecastHoverBgHex = "#66FFFFFF",
                ForecastTrackBgHex = "#220F172A",
                HighTempHex = "#DC2626",
                LowTempHex = "#0284C7",
                PrecipHex = "#0284C7",
                DefaultAccentHex = "#0284C7",
                DefaultGlowPrimaryHex = "#38BDF8",
                DefaultGlowSecondaryHex = "#93C5FD",
                SwatchTopHex = "#F4F8FD",
                SwatchBottomHex = "#DCE7F5"
            },
            new WidgetThemePalette
            {
                Id = "NordicSlate",
                DisplayName = "Nordic Slate",
                BgTopHex = "#1E293B",
                BgBottomHex = "#0F172A",
                SecondaryTextHex = "#E2E8F0",
                MutedTextHex = "#94A3B8",
                DefaultAccentHex = "#67E8F9",
                DefaultGlowPrimaryHex = "#22D3EE",
                DefaultGlowSecondaryHex = "#334155",
                SwatchTopHex = "#293548",
                SwatchBottomHex = "#0F172A"
            },
            new WidgetThemePalette
            {
                Id = "PureClear",
                DisplayName = "Clear Glass",
                OpacityMultiplier = 0.58,
                BgTopHex = "#060B16",
                BgBottomHex = "#040812",
                BorderTopHex = "#52FFFFFF",
                BorderMidHex = "#24FFFFFF",
                BorderBottomHex = "#14FFFFFF",
                SubCardBgHex = "#16FFFFFF",
                SubCardBorderHex = "#24FFFFFF",
                DefaultAccentHex = "#38BDF8",
                DefaultGlowPrimaryHex = "#38BDF8",
                DefaultGlowSecondaryHex = "#1E3A8A",
                SwatchTopHex = "#182438",
                SwatchBottomHex = "#0B111E"
            }
        };

        public static IReadOnlyList<AccentPreset> AccentPresets { get; } = new List<AccentPreset>
        {
            new AccentPreset { Id = "Auto", Label = "Auto", SwatchHex = "#64748B" },
            new AccentPreset { Id = "#38BDF8", Label = "Sky", SwatchHex = "#38BDF8" },
            new AccentPreset { Id = "#34D399", Label = "Mint", SwatchHex = "#34D399" },
            new AccentPreset { Id = "#FBBF24", Label = "Amber", SwatchHex = "#FBBF24" },
            new AccentPreset { Id = "#A78BFA", Label = "Violet", SwatchHex = "#A78BFA" },
            new AccentPreset { Id = "#FB7185", Label = "Rose", SwatchHex = "#FB7185" },
            new AccentPreset { Id = "#FB923C", Label = "Coral", SwatchHex = "#FB923C" }
        };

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
