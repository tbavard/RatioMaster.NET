using RatioMaster.ViewModels;

namespace RatioMaster.Views;

public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        ViewModel = App.GetService<UpdateViewModel>();
        InitializeComponent();
    }

    public UpdateViewModel ViewModel { get; }
}
