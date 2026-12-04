using YMH219_ImageClassifier.UI;

namespace YMH219_ImageClassifier;

internal static class Program
{
    /// <summary>Uygulamanın ana giriş noktası.</summary>
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}
