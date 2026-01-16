using System;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;

namespace Messenger.Client
{
    public partial class App : Application
    {
        private readonly IServiceProvider _serviceProvider;

        public App()
        {
            var services = new ServiceCollection();
            ConfigureServices(services);
            _serviceProvider = services.BuildServiceProvider();
        }

        private void ConfigureServices(IServiceCollection services)
        {
            // Здесь позже добавим регистрацию сервисов
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            
            // Создаем главное окно
            var mainWindow = new MainWindow();
            mainWindow.Show();
        }
    }
}