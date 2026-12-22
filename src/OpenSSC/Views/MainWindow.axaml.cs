using FluentAvalonia.UI.Windowing;

namespace OpenSSC.Views;

public partial class MainWindow : FAAppWindow
{
    public MainWindow()
    {
        InitializeComponent();
        // Draw our own title bar, as Windows 11 Settings does.
        TitleBar.ExtendsContentIntoTitleBar = true;
        TitleBar.Height = 48;
    }
}
