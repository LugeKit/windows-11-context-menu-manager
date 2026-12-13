using Microsoft.Win32;

namespace Windows11ContextMenuManager.Core;

public static class BuiltInMenus
{
    private const string ProgrammaticAccessOnlyValue = "ProgrammaticAccessOnly";
    private const string UserClassesRootPath = @"Software\Classes";

    private static readonly BuiltInDefinition[] Definitions =
    [
        new(
            Id: "B455F46E-E4AF-4035-B0A4-CF18D2F6F28E",
            VerbId: "pintohomefile",
            ResourceString: "@shell32.dll,-51608",
            FallbackName: "Add to Favorites",
            Targets:
            [
                new(
                    DetectHive: RegistryHive.ClassesRoot,
                    DetectKeyPath: @"*\shell\pintohomefile",
                    ShellSubKeyPath: @"Software\Classes\*\shell\pintohomefile",
                    TypeLabel: "File: *")
            ],
            IconAssetName: "windows.pintohomefile.svg",
            IconGlyph: "\uE734"),
        new(
            Id: "B455F46E-E4AF-4035-B0A4-CF18D2F6F28E",
            VerbId: "pintohome",
            ResourceString: "@shell32.dll,-51601",
            FallbackName: "Pin to Quick access",
            Targets:
            [
                new(
                    DetectHive: RegistryHive.ClassesRoot,
                    DetectKeyPath: @"Folder\shell\pintohome",
                    ShellSubKeyPath: @"Software\Classes\Folder\shell\pintohome",
                    TypeLabel: "Folder"),
                new(
                    DetectHive: RegistryHive.ClassesRoot,
                    DetectKeyPath: @"Drive\shell\pintohome",
                    ShellSubKeyPath: @"Software\Classes\Drive\shell\pintohome",
                    TypeLabel: "Drive"),
                new(
                    DetectHive: RegistryHive.ClassesRoot,
                    DetectKeyPath: @"Network\shell\pintohome",
                    ShellSubKeyPath: @"Software\Classes\Network\shell\pintohome",
                    TypeLabel: "Network")
            ],
            IconAssetName: "windows.pintohome.svg",
            IconGlyph: "\uE718")
    ];

    public static IReadOnlyList<BuiltInMenuItem> GetItems()
    {
        var items = new List<BuiltInMenuItem>(Definitions.Length);

        foreach (var def in Definitions)
        {
            var detectedTargets = def.Targets
                .Where(target => KeyExists(target.DetectHive, target.DetectKeyPath))
                .ToArray();

            if (detectedTargets.Length == 0)
                continue;

            var displayName = ShellResources.LoadIndirectString(def.ResourceString) ?? def.FallbackName;
            var shellSubKeyPaths = detectedTargets.Select(t => t.ShellSubKeyPath).ToArray();
            var types = detectedTargets.Select(t => t.TypeLabel).ToArray();

            items.Add(new BuiltInMenuItem(def.Id, displayName, def.VerbId, shellSubKeyPaths, types, def.IconAssetName, def.IconGlyph));
        }

        return items;
    }

    public static bool IsEnabled(BuiltInMenuItem item)
    {
        return item.ShellSubKeyPaths.Any(IsPathEnabled);
    }

    public static void SetEnabled(BuiltInMenuItem item, bool enabled, BlockScope writeScope)
    {
        if (enabled)
        {
            foreach (var subKeyPath in item.ShellSubKeyPaths)
            {
                RemoveDisableMarker(BlockScope.User, subKeyPath);
                RemoveDisableMarker(BlockScope.Machine, subKeyPath);
            }

            return;
        }

        using var baseKey = RegistryKey.OpenBaseKey((RegistryHive)writeScope, RegistryView.Default);

        foreach (var subKeyPath in item.ShellSubKeyPaths)
        {
            using var subKey = baseKey.CreateSubKey(subKeyPath, true);
            subKey.SetValue(ProgrammaticAccessOnlyValue, "", RegistryValueKind.String);
        }
    }

    private static bool IsPathEnabled(string subKeyPath)
    {
        return !HasDisableMarker(BlockScope.User, subKeyPath) &&
               !HasDisableMarker(BlockScope.Machine, subKeyPath);
    }

    private static bool HasDisableMarker(BlockScope scope, string subKeyPath)
    {
        using var baseKey = RegistryKey.OpenBaseKey((RegistryHive)scope, RegistryView.Default);
        using var subKey = baseKey.OpenSubKey(subKeyPath);
        return subKey?.GetValue(ProgrammaticAccessOnlyValue) is not null;
    }

    private static void RemoveDisableMarker(BlockScope scope, string subKeyPath)
    {
        if (!HasDisableMarker(scope, subKeyPath))
            return;

        using var baseKey = RegistryKey.OpenBaseKey((RegistryHive)scope, RegistryView.Default);

        using (var subKey = baseKey.OpenSubKey(subKeyPath, true))
        {
            if (subKey is null)
                return;

            subKey.DeleteValue(ProgrammaticAccessOnlyValue, false);
        }

        if (scope == BlockScope.User)
            DeleteEmptyKeyHierarchy(baseKey, subKeyPath);
    }

    private static void DeleteEmptyKeyHierarchy(RegistryKey baseKey, string subKeyPath)
    {
        var currentPath = subKeyPath;

        while (!string.Equals(currentPath, UserClassesRootPath, StringComparison.OrdinalIgnoreCase))
        {
            if (!IsEmptyKey(baseKey, currentPath))
                break;

            var lastSlash = currentPath.LastIndexOf('\\');
            if (lastSlash <= 0)
                break;

            var parentPath = currentPath[..lastSlash];
            var leafName = currentPath[(lastSlash + 1)..];
            using var parentKey = baseKey.OpenSubKey(parentPath, true);
            parentKey?.DeleteSubKey(leafName, false);

            currentPath = parentPath;
        }
    }

    private static bool IsEmptyKey(RegistryKey baseKey, string subKeyPath)
    {
        using var subKey = baseKey.OpenSubKey(subKeyPath);
        return subKey is { ValueCount: 0, SubKeyCount: 0 };
    }

    private static bool KeyExists(RegistryHive hive, string subKeyPath)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Default);
            using var subKey = baseKey.OpenSubKey(subKeyPath);
            return subKey is not null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private sealed record BuiltInTarget(
        RegistryHive DetectHive,
        string DetectKeyPath,
        string ShellSubKeyPath,
        string TypeLabel);

    private sealed record BuiltInDefinition(
        string Id,
        string VerbId,
        string ResourceString,
        string FallbackName,
        IReadOnlyList<BuiltInTarget> Targets,
        string IconAssetName,
        string IconGlyph);
}

public record BuiltInMenuItem(
    string Id,
    string DisplayName,
    string VerbId,
    IReadOnlyList<string> ShellSubKeyPaths,
    IReadOnlyList<string> Types,
    string IconAssetName,
    string IconGlyph);
