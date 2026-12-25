namespace KoklukBedrockModloader;

internal static class LauncherAppearance
{
#if FLUENT_VARIANT
    internal static readonly bool IsFluent = true;
#else
    internal static readonly bool IsFluent = false;
#endif
}