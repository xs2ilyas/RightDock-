using System.Windows.Media;

namespace RightDock.Modules
{
    /// <summary>
    /// Code-side mirror of the design tokens in ModuleTheme.xaml, for views that build
    /// rows and charts in C#. Keep the hex values in sync with the XAML tokens.
    /// </summary>
    internal static class Palette
    {
        internal const string AccentHex = "#1FD8A0";

        internal static readonly Brush Window = ModuleUtil.Brush("#151A23");
        internal static readonly Brush Card = ModuleUtil.Brush("#1B212C");
        internal static readonly Brush CardHover = ModuleUtil.Brush("#212836");
        internal static readonly Brush Control = ModuleUtil.Brush("#202733");
        internal static readonly Brush Border = ModuleUtil.Brush("#262E3B");
        internal static readonly Brush BorderStrong = ModuleUtil.Brush("#334052");
        internal static readonly Brush Divider = ModuleUtil.Brush("#1CFFFFFF");
        internal static readonly Brush Track = ModuleUtil.Brush("#232B38");

        internal static readonly Brush Text = ModuleUtil.Brush("#EEF1F6");
        internal static readonly Brush TextSecondary = ModuleUtil.Brush("#B4BDCB");
        internal static readonly Brush TextMuted = ModuleUtil.Brush("#7D8798");

        internal static readonly Brush Accent = ModuleUtil.Brush(AccentHex);
        internal static readonly Brush AccentHover = ModuleUtil.Brush("#46E3B4");
        internal static readonly Brush AccentSoft = ModuleUtil.Brush("#241FD8A0");
        internal static readonly Brush AccentSoftStrong = ModuleUtil.Brush("#661FD8A0");
        internal static readonly Brush OnAccent = ModuleUtil.Brush("#05231A");

        internal static readonly Brush Danger = ModuleUtil.Brush("#FF6B78");
        internal static readonly Brush DangerSoft = ModuleUtil.Brush("#24FF6B78");
        internal static readonly Brush Warning = ModuleUtil.Brush("#F5B455");
        internal static readonly Brush WarningSoft = ModuleUtil.Brush("#24F5B455");
        internal static readonly Brush Info = ModuleUtil.Brush("#6CB2FF");
        internal static readonly Brush InfoSoft = ModuleUtil.Brush("#246CB2FF");
        internal static readonly Brush Lilac = ModuleUtil.Brush("#B197F5");
        internal static readonly Brush LilacSoft = ModuleUtil.Brush("#24B197F5");
        internal static readonly Brush Rose = ModuleUtil.Brush("#F28CB8");
        internal static readonly Brush RoseSoft = ModuleUtil.Brush("#24F28CB8");
    }
}
