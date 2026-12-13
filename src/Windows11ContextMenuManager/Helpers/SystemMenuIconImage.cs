using System.Collections.Concurrent;
using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace Windows11ContextMenuManager.Helpers;

public sealed class SystemMenuIconImage : DrawingImage
{
    private const double FallbackGlyphEmSize = 20;
    private const string PrimaryFontName = "Segoe Fluent Icons";
    private const string FallbackFontName = "Segoe MDL2 Assets";
    private const string FileExplorerPackagePrefix = "MicrosoftWindows.Client.FileExp_";
    private const string DefaultFileExplorerPackage = "MicrosoftWindows.Client.FileExp_cw5n1h2txyewy";

    private static readonly Color LightAccentBlue = Color.FromRgb(0x00, 0x78, 0xD4);
    private static readonly Color DarkAccentBlue = Color.FromRgb(0x4C, 0xC2, 0xFF);

    private static readonly ConcurrentDictionary<(string AssetName, string FallbackGlyph), SystemMenuIconImage> Cache = new();
    private static readonly Lazy<string?> ExplorerImagesRoot = new(FindExplorerImagesRoot);
    private static readonly Lazy<IGlyphTypeface?> FallbackGlyphTypeface = new(ResolveFallbackGlyphTypeface);

    private readonly Drawing? _lightDrawing;
    private readonly Drawing? _darkDrawing;

    private SystemMenuIconImage(string assetName, string fallbackGlyph)
    {
        _lightDrawing = LoadThemeDrawing(assetName, isDark: false)
            ?? CreateFallbackGlyphDrawing(fallbackGlyph, LightAccentBlue);
        _darkDrawing = LoadThemeDrawing(assetName, isDark: true)
            ?? CreateFallbackGlyphDrawing(fallbackGlyph, DarkAccentBlue);

        ApplyCurrentTheme();

        if (Application.Current is { } app)
            app.ActualThemeVariantChanged += OnThemeVariantChanged;
    }

    public static SystemMenuIconImage Get(string assetName, string fallbackGlyph)
    {
        ArgumentException.ThrowIfNullOrEmpty(assetName);
        ArgumentException.ThrowIfNullOrEmpty(fallbackGlyph);
        return Cache.GetOrAdd((assetName, fallbackGlyph), static key => new SystemMenuIconImage(key.AssetName, key.FallbackGlyph));
    }

    private void OnThemeVariantChanged(object? sender, EventArgs e)
    {
        ApplyCurrentTheme();
        RaiseInvalidated(EventArgs.Empty);
    }

    private void ApplyCurrentTheme()
    {
        var isDark = Application.Current?.ActualThemeVariant == ThemeVariant.Dark;
        Drawing = isDark ? (_darkDrawing ?? _lightDrawing) : (_lightDrawing ?? _darkDrawing);
    }

    private static Drawing? LoadThemeDrawing(string assetName, bool isDark)
    {
        var root = ExplorerImagesRoot.Value;
        if (root is null)
            return null;

        var themeFolder = isDark ? "theme-dark" : "theme-light";
        var svgPath = Path.Combine(root, themeFolder, assetName);
        if (!File.Exists(svgPath))
            return null;

        try
        {
            return ParseSvgDrawing(svgPath);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Drawing? ParseSvgDrawing(string svgPath)
    {
        var doc = XDocument.Load(svgPath);
        var root = doc.Root;
        if (root is null)
            return null;

        var group = new DrawingGroup();

        if (TryParseViewBox(root.Attribute("viewBox")?.Value, out var viewBox))
        {
            group.Children.Add(new GeometryDrawing
            {
                Brush = Brushes.Transparent,
                Geometry = new RectangleGeometry(viewBox)
            });
        }

        var pathCount = 0;
        CollectPathDrawings(root, group.Children, ref pathCount);
        return pathCount > 0 ? group : null;
    }

    private static void CollectPathDrawings(XElement parent, DrawingCollection target, ref int pathCount)
    {
        foreach (var element in parent.Elements())
        {
            var name = element.Name.LocalName;
            if (name is "defs" or "clipPath" or "mask" or "symbol")
                continue;

            if (name == "path")
            {
                if (TryCreatePathDrawing(element) is { } drawing)
                {
                    target.Add(drawing);
                    pathCount++;
                }

                continue;
            }

            CollectPathDrawings(element, target, ref pathCount);
        }
    }

    private static GeometryDrawing? TryCreatePathDrawing(XElement pathElement)
    {
        var data = pathElement.Attribute("d")?.Value;
        var fill = pathElement.Attribute("fill")?.Value;
        if (string.IsNullOrWhiteSpace(data) ||
            string.IsNullOrWhiteSpace(fill) ||
            fill.Equals("none", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var color = Color.Parse(fill);
        if (double.TryParse(
                pathElement.Attribute("fill-opacity")?.Value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var opacity))
        {
            var alpha = (byte)Math.Clamp(Math.Round(color.A * opacity), 0, 255);
            color = Color.FromArgb(alpha, color.R, color.G, color.B);
        }

        return new GeometryDrawing
        {
            Geometry = StreamGeometry.Parse(data),
            Brush = new SolidColorBrush(color)
        };
    }

    private static bool TryParseViewBox(string? raw, out Rect viewBox)
    {
        viewBox = default;
        if (string.IsNullOrWhiteSpace(raw))
            return false;

        var parts = raw.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 4)
            return false;

        if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ||
            !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y) ||
            !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var width) ||
            !double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var height) ||
            width <= 0 ||
            height <= 0)
        {
            return false;
        }

        viewBox = new Rect(x, y, width, height);
        return true;
    }

    private static Drawing? CreateFallbackGlyphDrawing(string glyph, Color color)
    {
        var typeface = FallbackGlyphTypeface.Value;
        if (typeface is null)
            return null;

        var codepoint = (uint)char.ConvertToUtf32(glyph, 0);
        if (!typeface.TryGetGlyph(codepoint, out var glyphIndex))
            return null;

        var glyphRun = new GlyphRun(
            typeface,
            FallbackGlyphEmSize,
            glyph.AsMemory(),
            [glyphIndex]);

        return new GlyphRunDrawing
        {
            GlyphRun = glyphRun,
            Foreground = new SolidColorBrush(color)
        };
    }

    private static string? FindExplorerImagesRoot()
    {
        var systemApps = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "SystemApps");
        if (!Directory.Exists(systemApps))
            return null;

        var defaultCandidate = Path.Combine(
            systemApps,
            DefaultFileExplorerPackage,
            "FileExplorerExtensions",
            "Assets",
            "images",
            "contrast-standard");
        if (Directory.Exists(defaultCandidate))
            return defaultCandidate;

        try
        {
            foreach (var dir in Directory.EnumerateDirectories(systemApps, $"{FileExplorerPackagePrefix}*"))
            {
                var candidate = Path.Combine(
                    dir,
                    "FileExplorerExtensions",
                    "Assets",
                    "images",
                    "contrast-standard");
                if (Directory.Exists(candidate))
                    return candidate;
            }
        }
        catch (Exception)
        {
            // Ignore access errors when probing SystemApps.
        }

        return null;
    }

    private static IGlyphTypeface? ResolveFallbackGlyphTypeface()
    {
        if (FontManager.Current.TryGetGlyphTypeface(new Typeface(PrimaryFontName), out var primary))
            return primary;

        if (FontManager.Current.TryGetGlyphTypeface(new Typeface(FallbackFontName), out var fallback))
            return fallback;

        return null;
    }
}
