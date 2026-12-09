using Microsoft.Win32;

namespace Windows11ContextMenuManager.Core;

public static class BuiltInMenus
{
    private const string ProgrammaticAccessOnlyValue = "ProgrammaticAccessOnly";

    private static readonly BuiltInDefinition[] Definitions =
    [
        new(
            Id: "B455F46E-E4AF-4035-B0A4-CF18D2F6F28E",
            VerbId: "pintohomefile",
            ResourceString: "@shell32.dll,-51608",
            FallbackName: "Add to Favorites",
            DetectHive: RegistryHive.ClassesRoot,
            DetectKeyPath: @"*\shell\pintohomefile",
            ShellSubKeyPath: @"Software\Classes\*\shell\pintohomefile",
            Types: ["File: *"])
    ];

    public static IReadOnlyList<BuiltInMenuItem> GetItems()
    {
        var items = new List<BuiltInMenuItem>(Definitions.Length);
        foreach (var def in Definitions)
        {
            if (!KeyExists(def.DetectHive, def.DetectKeyPath))
                continue;

            var displayName = ShellResources.LoadIndirectString(def.ResourceString) ?? def.FallbackName;
            items.Add(new BuiltInMenuItem(def.Id, displayName, def.VerbId, def.ShellSubKeyPath, def.Types));
        }

        return items;
    }

    public static bool IsEnabled(BuiltInMenuItem item)
    {
        return !HasDisableMarker(BlockScope.User, item.ShellSubKeyPath) &&
               !HasDisableMarker(BlockScope.Machine, item.ShellSubKeyPath);
    }

    public static void SetEnabled(BuiltInMenuItem item, bool enabled, BlockScope writeScope)
    {
        if (enabled)
        {
            RemoveDisableMarker(BlockScope.User, item.ShellSubKeyPath);
            RemoveDisableMarker(BlockScope.Machine, item.ShellSubKeyPath);
            return;
        }

        using var baseKey = RegistryKey.OpenBaseKey((RegistryHive)writeScope, RegistryView.Default);
        using var subKey = baseKey.CreateSubKey(item.ShellSubKeyPath, true);
        subKey.SetValue(ProgrammaticAccessOnlyValue, "", RegistryValueKind.String);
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
        bool shouldDeleteEmptyKey;
        using (var subKey = baseKey.OpenSubKey(subKeyPath, true))
        {
            if (subKey is null)
                return;

            subKey.DeleteValue(ProgrammaticAccessOnlyValue, false);
            shouldDeleteEmptyKey = scope == BlockScope.User &&
                                   subKey.ValueCount == 0 &&
                                   subKey.SubKeyCount == 0;
        }

        if (shouldDeleteEmptyKey)
            DeleteSubKey(baseKey, subKeyPath);
    }

    private static void DeleteSubKey(RegistryKey baseKey, string subKeyPath)
    {
        var lastSlash = subKeyPath.LastIndexOf('\\');
        if (lastSlash <= 0)
            return;

        var parentPath = subKeyPath[..lastSlash];
        var leafName = subKeyPath[(lastSlash + 1)..];
        using var parentKey = baseKey.OpenSubKey(parentPath, true);
        parentKey?.DeleteSubKey(leafName, false);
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

    private sealed record BuiltInDefinition(
        string Id,
        string VerbId,
        string ResourceString,
        string FallbackName,
        RegistryHive DetectHive,
        string DetectKeyPath,
        string ShellSubKeyPath,
        IReadOnlyList<string> Types);
}

public record BuiltInMenuItem(
    string Id,
    string DisplayName,
    string VerbId,
    string ShellSubKeyPath,
    IReadOnlyList<string> Types);
