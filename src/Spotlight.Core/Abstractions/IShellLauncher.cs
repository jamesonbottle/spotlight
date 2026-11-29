namespace Spotlight.Core.Abstractions;

/// <summary>Performs the action for a chosen result. Implemented in <c>Spotlight.Native</c>.</summary>
public interface IShellLauncher
{
    /// <summary>Opens a file, folder, app, or URI with its default handler.</summary>
    void Open(string target);

    /// <summary>Opens the containing folder in Explorer with the item selected.</summary>
    void Reveal(string path);

    /// <summary>Launches <paramref name="target"/> elevated.</summary>
    void RunAsAdministrator(string target);
}
