namespace MoloMax;

/// <summary>Version shown in the app, the About box, the scripting API and the release zip name.</summary>
public static class AppInfo
{
    public static readonly string Version = typeof(AppInfo).Assembly.GetName().Version!.ToString(3);
    public const string Name = "Polymorph";
    public const string Tagline = "3D modelling for GTA V & FiveM";
}
