using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Assets;
using Notes.Features.EntryActions;

namespace Notes.Features.ZippedFolders;

public static class ZippedFolderServices
{
    /// <summary>
    /// The archived folders (docs/development/zipped-folders.md): zipping and unzipping them safely, when that is done, the gate in front of
    /// the requests that need one unzipped, the job that zips them again, the archive button (zipping them at once), and what needs attention. Settings that make no sense don't let the app start.
    /// </summary>
    public static IServiceCollection AddArchivedFolders(this IServiceCollection services, ArchivesConfig settings)
    {
        settings.Check();
        _ = services.AddSingleton(settings);
        _ = services.AddSingleton<FolderArchiver>();
        _ = services.AddSingleton<ArchiveSettingsResolver>();
        _ = services.AddSingleton<ArchivePasswords>();
        _ = services.AddSingleton<Passwords.IPasswordWitness>(provider => provider.GetRequiredService<ArchivePasswords>());
        _ = services.AddSingleton<Problems.FolderProblems>();
        _ = services.AddSingleton<FolderStates>();
        _ = services.AddSingleton<ArchivedFolders>();
        _ = services.AddSingleton<FolderPasswords>();
        _ = services.AddSingleton<UnzippedCopies>();
        _ = services.AddSingleton<Problems.FolderProblemFinder>();
        _ = services.AddSingleton<FolderUses>();
        _ = services.AddSingleton<FolderUnzipper>();
        _ = services.AddSingleton<FolderZipper>();
        _ = services.AddSingleton<LeftoverDeletion>();
        _ = services.AddSingleton<UnzippedCopyMover>();
        _ = services.AddSingleton<ArchiveEncryption>();
        _ = services.AddSingleton<FolderContentsMover>();
        _ = services.AddSingleton<ArchivingSwitch>();
        _ = services.AddSingleton<ArchivingReconciler>();
        _ = services.AddSingleton<ArchivedFolderRecovery>();
        _ = services.AddSingleton<Problems.ProblemSolver>();
        _ = services.AddSingleton<Problems.ProblemsForUsers>();
        _ = services.AddSingleton<Problems.ProblemsForPages>();
        _ = services.AddSingleton<Problems.ProblemPages>();
        _ = services.AddSingleton<ZippedContentsReader>();
        services.TryAddSingleton<Problems.ProblemTexts>();
        // (Tell the pages over their live connections which folders need attention, and when that is found)
        _ = services.AddHostedService<Problems.ProblemLiveUpdates>();
        _ = services.AddHostedService<Problems.ProblemNotifications>();
        _ = services.AddSingleton<ArchiveGate>();
        _ = services.AddSingleton<ArchivePasswordPrompt>();
        _ = services.AddSingleton<Configuration.ArchiveEncryptionChanges>();
        _ = services.AddScoped<ZipIdleArchivesJob>();
        // (Tells the pages over their live connections which are being unzipped or zipped)
        _ = services.AddHostedService<ArchivedFolderLiveUpdates>();
        services.TryAddSingleton<UnzipTexts>();
        return services.AddComponentStyles("Features/ZippedFolders/_Unzipping.css", Problems._FolderProblems.Styles)
            .AddEntryAction<ZipHandler>().AddEntryAction<ZippingHandler>().AddEntryAction<Problems.ProblemHandler>();
    }
}
