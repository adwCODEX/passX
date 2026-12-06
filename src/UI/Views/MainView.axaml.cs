using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using passX.Services;
using passX.ViewModels;

namespace passX.Views;

public partial class MainView : UserControl
{
    public MainView()
    {
        InitializeComponent();

        Loaded += (_, _) => AvaloniaPlatformServices.RegisterRootVisual(this);

        AddHandler(PointerPressedEvent, OnUserInput, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnUserInput, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnUserInput, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        AddHandler(TextInputEvent, OnUserInput, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private void OnUserInput(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.RecordUserActivity();
        }
    }
}
