// Точка входа графического приложения и настройки Avalonia.
// Точка входа графического приложения и настройки Avalonia.
using System;
using Avalonia;

namespace PixelArt.App;
// Класс запуска GUI-приложения и создания конфигурации Avalonia.
class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    // Запускает главное окно и передаёт ему аргументы командной строки.
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    // Avalonia configuration, don't remove; also used by visual designer.
    // Настраивает Avalonia для доступной операционной системы.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder
            .Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .LogToTrace();
}
