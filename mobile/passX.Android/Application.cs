using Android.App;
using Android.Runtime;
using Avalonia;
using Avalonia.Android;

namespace passX.Android
{
    [Application]
    public class Application : AvaloniaAndroidApplication<App>
    {
        protected Application(nint javaReference, JniHandleOwnership transfer) : base(javaReference, transfer)
        {
        }

        protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
        {
            App.ConfigurePlatformServices(() => new AndroidPlatformServices(this));
            return base.CustomizeAppBuilder(builder)
                .WithInterFont();
        }
    }
}
