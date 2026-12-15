using System.Reflection;

namespace RatioMaster.Views;

public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();
    }

    public string VersionText
    {
        get
        {
            var version = typeof(AboutPage).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                ?? typeof(AboutPage).Assembly.GetName().Version?.ToString()
                ?? "unknown";
            return "Version " + version.Split('+')[0];
        }
    }
}
