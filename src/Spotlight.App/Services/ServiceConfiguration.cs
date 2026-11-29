using Microsoft.Extensions.DependencyInjection;
using Spotlight.App.ViewModels;
using Spotlight.Core.Abstractions;
using Spotlight.Core.Querying;
using Spotlight.Indexing;
using Spotlight.Indexing.Crawling;
using Spotlight.Indexing.Storage;
using Spotlight.Indexing.Tracking;
using Spotlight.Native.Shell;
using Spotlight.Providers.Apps;
using Spotlight.Providers.Calculator;
using Spotlight.Providers.Commands;
using Spotlight.Providers.Files;
using Spotlight.Providers.Web;

namespace Spotlight.App.Services;

/// <summary>Composition root. Everything is constructor-injected; nothing else in the app uses the container directly.</summary>
internal static class ServiceConfiguration
{
    public static ServiceProvider Build()
    {
        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Spotlight");

        var services = new ServiceCollection();

        // Index + usage
        var store = new SqliteIndexStore(Path.Combine(dataDirectory, "index.db"));
        services.AddSingleton(store);
        services.AddSingleton<IFileIndex>(store);
        services.AddSingleton<IIndexWriter>(store);
        services.AddSingleton<SqliteUsageTracker>();
        services.AddSingleton<IUsageTracker>(sp => sp.GetRequiredService<SqliteUsageTracker>());

        // Crawling
        services.AddSingleton<IChangeTracker, FileSystemWatcherChangeTracker>();
        services.AddSingleton<FileCrawler>();
        services.AddSingleton(sp => new IndexCoordinator(
            sp.GetRequiredService<FileCrawler>(),
            sp.GetRequiredService<IIndexWriter>(),
            sp.GetRequiredService<IChangeTracker>(),
            [Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)]));
        services.AddSingleton<IndexingService>();

        // Providers (order is irrelevant: they run in parallel)
        services.AddSingleton<IResultProvider>(new StartMenuAppProvider(StartMenuAppProvider.DefaultRoots()));
        services.AddSingleton<IResultProvider, FileResultProvider>();
        services.AddSingleton<IResultProvider, CalculatorProvider>();
        services.AddSingleton<IResultProvider, BuiltInCommandsProvider>();
        services.AddSingleton<IResultProvider>(new WebSearchProvider());

        // Search + shell
        services.AddSingleton(sp => new SearchEngine(
            sp.GetServices<IResultProvider>(),
            sp.GetRequiredService<IUsageTracker>()));
        services.AddSingleton<IShellLauncher, ShellLauncher>();

        // UI
        services.AddSingleton<LauncherViewModel>();
        services.AddSingleton<LauncherWindow>();

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });
    }
}
