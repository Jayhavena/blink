using System;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

internal static class DesktopTheme
{
    static bool SystemDark()
    {
        try
        {
            return Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1) is 0;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return false; }
    }

    internal static void Apply(Appearance theme, Forms.ContextMenuStrip menu)
    {
        bool dark = theme == Appearance.Dark || (theme == Appearance.System && SystemDark());
        bool contrast = SystemParameters.HighContrast;
        var app = Application.Current;
        // Fluent handles calendar, scroll bars, title bar and system controls.
#pragma warning disable WPF0001
        app.ThemeMode = contrast ? ThemeMode.System : dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        void Set(string key, string light, string night, Brush highContrast)
        {
            Brush brush = contrast ? highContrast : new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
            if (brush.CanFreeze) brush.Freeze();
            app.Resources[key] = brush;
        }
        Set("Paper", "#FFFFFF", "#21252A", SystemColors.WindowBrush);
        Set("Rail", "#F3F5F7", "#1B1E22", SystemColors.WindowBrush);
        Set("Field", "#F6F8F9", "#2B3036", SystemColors.WindowBrush);
        Set("Ink", "#20272D", "#F2F5F7", SystemColors.WindowTextBrush);
        Set("Muted", "#55636C", "#B2BBC2", SystemColors.WindowTextBrush);
        Set("Stroke", "#CFD6DA", "#484F55", SystemColors.WindowTextBrush);
        Set("Rule", "#E2E6E9", "#383E44", SystemColors.WindowTextBrush);
        Set("Accent", "#006F61", "#84DECA", SystemColors.HighlightBrush);
        Set("OnAccent", "#FFFFFF", "#112B27", SystemColors.HighlightTextBrush);
        Set("Selection", "#DCEFEA", "#24413F", SystemColors.WindowBrush);
        Set("Wash", "#F1F9F7", "#273633", SystemColors.WindowBrush);
        Set("Danger", "#A33220", "#FFB990", SystemColors.WindowTextBrush);
        menu.Renderer = dark && !contrast ? new Forms.ToolStripProfessionalRenderer(new DarkMenu()) :
            new Forms.ToolStripSystemRenderer();
        menu.ForeColor = dark && !contrast ? Drawing.Color.WhiteSmoke : Drawing.SystemColors.MenuText;
        menu.BackColor = dark && !contrast ? DarkMenu.Ground : Drawing.SystemColors.Menu;
    }

    sealed class DarkMenu : Forms.ProfessionalColorTable
    {
        internal static readonly Drawing.Color Ground = Drawing.Color.FromArgb(33, 37, 42);
        public override Drawing.Color ToolStripDropDownBackground => Ground;
        public override Drawing.Color ImageMarginGradientBegin => Ground;
        public override Drawing.Color ImageMarginGradientMiddle => Ground;
        public override Drawing.Color ImageMarginGradientEnd => Ground;
        public override Drawing.Color MenuItemSelected => Drawing.Color.FromArgb(36, 65, 63);
        public override Drawing.Color MenuItemBorder => Drawing.Color.Teal;
        public override Drawing.Color CheckBackground => Drawing.Color.Teal;
    }
}
