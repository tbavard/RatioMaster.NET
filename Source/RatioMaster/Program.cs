namespace RatioMaster_source
{
    using System;
    using System.Text;
    using System.Windows.Forms;

    internal static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        internal static void Main()
        {
            // Register encoding provider for legacy codepages (28591, 1252)
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false); // Must come BEFORE SetColorMode
            Application.SetColorMode(SystemColorMode.System);

            Application.Run(new MainForm());
        }
    }
}
