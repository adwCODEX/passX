using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace passX.Views;

public partial class UnlockVaultView : UserControl
{
    public UnlockVaultView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => FocusPasswordBox();
        DataContextChanged += (_, _) => FocusPasswordBox();
    }

    private void FocusPasswordBox()
    {
        Dispatcher.UIThread.Post(() => MasterPasswordBox.Focus(), DispatcherPriority.Input);
    }
}
