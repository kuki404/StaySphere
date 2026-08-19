using MudBlazor;

namespace StaySphere.Web;

/// <summary>
/// A deep-blue/amber palette (nights and check-in-desk brass), distinct from BookIt's teal/indigo,
/// TaskFlow's violet/amber, and ShopSphere's emerald/coral. Unlike the other three, this defines a
/// full Typography scale and LayoutProperties tokens — they only set 5 palette keys and leave
/// everything else at MudBlazor's default.
/// </summary>
public static class AppTheme
{
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1E3A5F",
            Secondary = "#C08A2E",
            Tertiary = "#0F766E",
            AppbarBackground = "#1E3A5F",
            AppbarText = "#F8FAFC",
            Background = "#F7F8FA",
            Surface = "#FFFFFF",
            DrawerBackground = "#FFFFFF",
            Success = "#2E7D4F",
            Warning = "#C08A2E",
            Error = "#B3261E",
            Info = "#2563EB",
            TextPrimary = "#1B1F27",
            TextSecondary = "#5B6472"
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#6E9CCB",
            Secondary = "#E0B15C",
            Tertiary = "#2DD4BF",
            AppbarBackground = "#0E1826",
            AppbarText = "#F1F5F9",
            Background = "#0B121C",
            Surface = "#131C29",
            DrawerBackground = "#101826",
            Success = "#4ADE80",
            Warning = "#E0B15C",
            Error = "#F87171",
            Info = "#60A5FA",
            TextPrimary = "#E7ECF3",
            TextSecondary = "#9AA6B4"
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = ["Segoe UI", "Helvetica Neue", "Helvetica", "Arial", "sans-serif"] },
            H1 = new H1Typography { FontSize = "2.75rem", FontWeight = "600", LineHeight = "1.15" },
            H2 = new H2Typography { FontSize = "2.1rem", FontWeight = "600", LineHeight = "1.2" },
            H3 = new H3Typography { FontSize = "1.65rem", FontWeight = "600", LineHeight = "1.25" },
            H4 = new H4Typography { FontSize = "1.35rem", FontWeight = "600", LineHeight = "1.3" },
            H5 = new H5Typography { FontSize = "1.1rem", FontWeight = "600", LineHeight = "1.35" },
            H6 = new H6Typography { FontSize = "1rem", FontWeight = "600", LineHeight = "1.4" },
            Button = new ButtonTypography { FontWeight = "600", TextTransform = "none" }
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "10px",
            DrawerWidthLeft = "270px",
            AppbarHeight = "64px"
        }
    };
}
