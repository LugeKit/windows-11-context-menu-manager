using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;

namespace Windows11ContextMenuManager.Controls;

public partial class MenuItemCard : UserControl
{
    public static readonly StyledProperty<IImage?> IconProperty =
        AvaloniaProperty.Register<MenuItemCard, IImage?>(nameof(Icon));

    public static readonly StyledProperty<string?> TitleProperty =
        AvaloniaProperty.Register<MenuItemCard, string?>(nameof(Title));

    public static readonly StyledProperty<string?> HeaderSuffixProperty =
        AvaloniaProperty.Register<MenuItemCard, string?>(nameof(HeaderSuffix));

    public static readonly StyledProperty<ICommand?> CopyCommandProperty =
        AvaloniaProperty.Register<MenuItemCard, ICommand?>(nameof(CopyCommand));

    public static readonly StyledProperty<object?> ActionContentProperty =
        AvaloniaProperty.Register<MenuItemCard, object?>(nameof(ActionContent));

    public static readonly StyledProperty<IEnumerable<string>?> ContextMenuTypesProperty =
        AvaloniaProperty.Register<MenuItemCard, IEnumerable<string>?>(nameof(ContextMenuTypes));

    public static readonly StyledProperty<object?> FooterContentProperty =
        AvaloniaProperty.Register<MenuItemCard, object?>(nameof(FooterContent));

    public static readonly StyledProperty<bool> ShowFooterProperty =
        AvaloniaProperty.Register<MenuItemCard, bool>(nameof(ShowFooter), defaultValue: true);

    public static readonly StyledProperty<bool> IsExpandedProperty =
        AvaloniaProperty.Register<MenuItemCard, bool>(
            nameof(IsExpanded),
            defaultBindingMode: BindingMode.TwoWay);

    public static readonly DirectProperty<MenuItemCard, bool> HasIconProperty =
        AvaloniaProperty.RegisterDirect<MenuItemCard, bool>(nameof(HasIcon), o => o.HasIcon);

    public static readonly DirectProperty<MenuItemCard, bool> HasHeaderSuffixProperty =
        AvaloniaProperty.RegisterDirect<MenuItemCard, bool>(nameof(HasHeaderSuffix), o => o.HasHeaderSuffix);

    public static readonly DirectProperty<MenuItemCard, bool> HasCopyCommandProperty =
        AvaloniaProperty.RegisterDirect<MenuItemCard, bool>(nameof(HasCopyCommand), o => o.HasCopyCommand);

    public static readonly DirectProperty<MenuItemCard, bool> IsFooterVisibleProperty =
        AvaloniaProperty.RegisterDirect<MenuItemCard, bool>(nameof(IsFooterVisible), o => o.IsFooterVisible);

    private bool _hasIcon;
    private bool _hasHeaderSuffix;
    private bool _hasCopyCommand;
    private bool _isFooterVisible;

    public IImage? Icon
    {
        get => GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public string? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? HeaderSuffix
    {
        get => GetValue(HeaderSuffixProperty);
        set => SetValue(HeaderSuffixProperty, value);
    }

    public ICommand? CopyCommand
    {
        get => GetValue(CopyCommandProperty);
        set => SetValue(CopyCommandProperty, value);
    }

    public object? ActionContent
    {
        get => GetValue(ActionContentProperty);
        set => SetValue(ActionContentProperty, value);
    }

    public IEnumerable<string>? ContextMenuTypes
    {
        get => GetValue(ContextMenuTypesProperty);
        set => SetValue(ContextMenuTypesProperty, value);
    }

    public object? FooterContent
    {
        get => GetValue(FooterContentProperty);
        set => SetValue(FooterContentProperty, value);
    }

    public bool ShowFooter
    {
        get => GetValue(ShowFooterProperty);
        set => SetValue(ShowFooterProperty, value);
    }

    public bool IsExpanded
    {
        get => GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }

    public bool HasIcon => _hasIcon;

    public bool HasHeaderSuffix => _hasHeaderSuffix;

    public bool HasCopyCommand => _hasCopyCommand;

    public bool IsFooterVisible => _isFooterVisible;

    static MenuItemCard()
    {
        IconProperty.Changed.AddClassHandler<MenuItemCard>((c, _) => c.UpdateHasIcon());
        HeaderSuffixProperty.Changed.AddClassHandler<MenuItemCard>((c, _) => c.UpdateHasHeaderSuffix());
        CopyCommandProperty.Changed.AddClassHandler<MenuItemCard>((c, _) => c.UpdateHasCopyCommand());
        FooterContentProperty.Changed.AddClassHandler<MenuItemCard>((c, _) => c.UpdateIsFooterVisible());
        ShowFooterProperty.Changed.AddClassHandler<MenuItemCard>((c, _) => c.UpdateIsFooterVisible());
    }

    public MenuItemCard()
    {
        InitializeComponent();
    }

    private void UpdateHasIcon()
    {
        SetAndRaise(HasIconProperty, ref _hasIcon, Icon is not null);
    }

    private void UpdateHasHeaderSuffix()
    {
        SetAndRaise(HasHeaderSuffixProperty, ref _hasHeaderSuffix, !string.IsNullOrWhiteSpace(HeaderSuffix));
    }

    private void UpdateHasCopyCommand()
    {
        SetAndRaise(HasCopyCommandProperty, ref _hasCopyCommand, CopyCommand is not null);
    }

    private void UpdateIsFooterVisible()
    {
        SetAndRaise(IsFooterVisibleProperty, ref _isFooterVisible, ShowFooter && FooterContent is not null);
    }
}
