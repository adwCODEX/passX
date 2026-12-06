using Avalonia.Controls;
using passX.ViewModels;

namespace passX.Views;

public partial class VaultWorkspaceView : UserControl
{
    public VaultWorkspaceView()
    {
        InitializeComponent();
        SizeChanged += (_, e) =>
        {
            if (DataContext is VaultWorkspaceViewModel vm)
            {
                vm.IsCompactLayout = e.NewSize.Width < 760;
            }
        };
    }
}
