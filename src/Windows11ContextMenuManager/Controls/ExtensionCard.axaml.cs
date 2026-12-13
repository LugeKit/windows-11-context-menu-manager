using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace Windows11ContextMenuManager.Controls;

public partial class ExtensionCard : UserControl
{
    public static readonly StyledProperty<Bitmap?> IconProperty =
        AvaloniaProperty.Register<ExtensionCard, Bitmap?>(nameof(Icon));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<ExtensionCard, string?>(nameof(Title));

    public static readonly StyledProperty<string?> TargetsProperty =
        AvaloniaProperty.Register<ExtensionCard, string?>(nameof(Targets));

    public static readonly StyledProperty<object?> ActionContentProperty =
        AvaloniaProperty.Register<ExtensionCard, object?>(nameof(ActionContent));

    public static readonly DirectProperty<ExtensionCard, bool> HasIconProperty =
        AvaloniaProperty.RegisterDirect<ExtensionCard, bool>(nameof(HasIcon), o => o.HasIcon);

    public Bitmap? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Targets
    {
        get => GetValue(TargetsProperty);
        set => SetValue(TargetsProperty, value);
    }

    public object? ActionContent
    {
        get => GetValue(ActionContentProperty);
        set => SetValue(ActionContentProperty, value);
    }

    public bool HasIcon => Icon is not null;

    static ExtensionCard()
    {
        IconProperty.Changed.AddClassHandler<ExtensionCard>((c, _) =>
            c.RaisePropertyChanged(HasIconProperty, !c.HasIcon, c.HasIcon));
    }

    public ExtensionCard()
    {
        InitializeComponent();
    }
}
