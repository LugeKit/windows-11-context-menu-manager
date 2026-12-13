using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Windows11ContextMenuManager.Core;

public static partial class ShellResources
{
    private const uint ClsCtxLocalServer = 0x4;
    private const ushort PrimaryLangMask = 0x03FF;
    private const ushort LangChinese = 0x04;
    private static readonly Guid IidExplorerCommand = new("a08ce4d0-fa25-44ab-b57c-c7b1c323e0b9");

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int SHLoadIndirectString(
        string pszSource,
        char* pszOutBuf,
        uint cchOutBuf,
        nint ppvReserved);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid rclsid,
        nint pUnkOuter,
        uint dwClsContext,
        in Guid riid,
        out nint ppv);

    [LibraryImport("kernel32.dll")]
    private static partial ushort GetUserDefaultUILanguage();

    public static bool IsChineseUiLanguage() =>
        (GetUserDefaultUILanguage() & PrimaryLangMask) == LangChinese;

    public static unsafe string? LoadIndirectString(string source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return null;

        const int bufferSize = 512;
        var buffer = stackalloc char[bufferSize];
        var hr = SHLoadIndirectString(source, buffer, bufferSize, nint.Zero);
        if (hr != 0)
            return null;

        var text = new string(buffer);
        return CleanDisplayText(text);
    }

    public static unsafe ExplorerCommandMetadata? TryGetExplorerCommandMetadata(string clsidText)
    {
        if (!Guid.TryParse(clsidText, out var clsid))
            return null;

        var hr = CoCreateInstance(
            in clsid,
            nint.Zero,
            ClsCtxLocalServer,
            in IidExplorerCommand,
            out var commandPtr);
        if (hr != 0 || commandPtr == nint.Zero)
            return null;

        try
        {
            var title = CleanDisplayText(ReadExplorerCommandString(commandPtr, vtableIndex: 3));
            var icon = ParseIconLocation(ReadExplorerCommandString(commandPtr, vtableIndex: 4));

            if (title is null && icon is null)
                return null;

            return new ExplorerCommandMetadata(title, icon);
        }
        finally
        {
            Marshal.Release(commandPtr);
        }
    }

    private static unsafe string? ReadExplorerCommandString(nint commandPtr, int vtableIndex)
    {
        try
        {
            var vtable = *(nint**)commandPtr;
            var getter = (delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)vtable[vtableIndex];
            nint resultPtr = nint.Zero;
            var hr = getter(commandPtr, nint.Zero, &resultPtr);
            if (hr != 0 || resultPtr == nint.Zero)
                return null;

            try
            {
                return Marshal.PtrToStringUni(resultPtr);
            }
            finally
            {
                Marshal.FreeCoTaskMem(resultPtr);
            }
        }
        catch (Exception)
        {
            return null;
        }
    }

    internal static IconLocation? ParseIconLocation(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var text = raw.Trim();
        int? resourceIndex = null;

        var lastComma = text.LastIndexOf(',');
        if (lastComma > 0 && int.TryParse(
                text[(lastComma + 1)..].Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var parsedIndex))
        {
            resourceIndex = parsedIndex;
            text = text[..lastComma].Trim();
        }

        text = text.Trim('"').Trim();
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var expandedPath = Environment.ExpandEnvironmentVariables(text).Replace('/', '\\');
        return string.IsNullOrWhiteSpace(expandedPath)
            ? null
            : new IconLocation(expandedPath, resourceIndex);
    }

    internal static string? CleanDisplayText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var cleaned = ParenthesizedAcceleratorRegex().Replace(text, "");
        cleaned = cleaned
            .Replace("&&", "\0")
            .Replace("&", "")
            .Replace("\0", "&")
            .Replace("\u200B", "")
            .Trim();

        return string.IsNullOrWhiteSpace(cleaned) ? null : cleaned;
    }

    [GeneratedRegex(@"\(&[A-Za-z0-9]\)")]
    private static partial Regex ParenthesizedAcceleratorRegex();
}

public sealed record IconLocation(string FilePath, int? ResourceIndex);

public sealed record ExplorerCommandMetadata(string? Title, IconLocation? Icon);
