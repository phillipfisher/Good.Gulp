#if TOOLS
using Godot;

namespace GoodGulp.Addons;

/// <summary>Adds to Android exports what Good.Family.Client's own targets add to .NET for Android apps.</summary>
[Tool]
public partial class FamilyExportPlugin : EditorPlugin
{
    private readonly FamilyManifest _manifest = new();

    public override void _EnterTree() => AddExportPlugin(_manifest);

    public override void _ExitTree() => RemoveExportPlugin(_manifest);
}

[Tool]
public partial class FamilyManifest : EditorExportPlugin
{
    public override string _GetName() => "GoodFamilyManifest";

    public override bool _SupportsPlatform(EditorExportPlatform platform) => platform is EditorExportPlatformAndroid;

    // Same content as buildTransitive/GoodFamilyManifest.xml in the pinned client package; a test compares them.
    public override string _GetAndroidManifestElementContents(EditorExportPlatform platform, bool debug) => """
        <uses-permission android:name="com.phillipfisher.goodfamily.permission.ACCESS_FAMILY" />
        <queries>
            <package android:name="com.phillipfisher.goodfamily" />
            <provider android:authorities="com.phillipfisher.goodfamily.provider" />
        </queries>
        """;
}
#endif
