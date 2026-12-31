using Microsoft.Extensions.DependencyInjection.Extensions;
using Notes.Features.Components.Archive;
using Notes.Features.Components.Assets;
using Notes.Features.Components.Breadcrumb;
using Notes.Features.Components.Busy;
using Notes.Features.Components.Create;
using Notes.Features.Components.CreateOther;
using Notes.Features.Components.Delete;
using Notes.Features.Components.DocumentedProperties;
using Notes.Features.Components.Download;
using Notes.Features.Components.Pinning;
using Notes.Features.Components.Rename;
using Notes.Features.Components.Selection;
using Notes.Features.Components.Toast;
using Notes.Features.Components.Toolbar;
using Notes.Features.Components.Transfer;
using Notes.Features.Components.Upload;
using Notes.Features.EntryActions;
using Notes.Features.Fragments;

namespace Notes.Features.Components;

public static class ComponentServices
{
    /// <summary>
    /// The parts of the pages: the toolbar and the breadcrumb, and those that change or download the entries (selection, copy, move, delete,
    /// create, rename, upload, download).
    /// </summary>
    public static IServiceCollection AddComponents(this IServiceCollection services)
    {
        // The selections live in memory of this process only: fine for a single instance, but a restart forgets them and several instances
        // would not share them. For that, ISelectionService needs a shared store (e.g. a distributed cache).
        _ = services.AddSingleton<ISelectionService, SelectionService>();
        _ = services.AddSingleton<TransferPlanner>();
        _ = services.AddSingleton<TransferExecutor>();
        _ = services.AddSingleton<ITransferService, TransferService>();
        _ = services.AddSingleton<IZipService, ZipService>();
        _ = services.AddSingleton<IUploadService, UploadService>();
        _ = services.AddSingleton<UploadedArchiveUnzipper>().AddSingleton<UnzipChoices>().AddSingleton<IncomingOwnFiles>();
        _ = services.AddSingleton<DownloadedOwnFiles>();
        _ = services.AddSingleton<SelectionStatusReader>();
        _ = services.AddSingleton<OptionChanges.OptionWriter>();
        _ = services.AddSingleton<SelectedRedirects.SelectedRedirectFinder>().AddSingleton<SelectedRedirects.RedirectTransfer>();
        _ = services.AddSingleton<PinOffers>().AddSingleton<PinWriter>().AddSingleton<SelectionPinner>();
        _ = services.AddSingleton<Operations.StorageOperations>();
        _ = services.AddSingleton<Operations.OngoingWork>();
        _ = services.AddHostedService(provider => provider.GetRequiredService<Operations.OngoingWork>());
        _ = services.AddSingleton<ZippedFolders.NewEntryLocks>();
        _ = services.AddSingleton<Operations.Switching.StorageOperationsSwitch>();
        _ = services.AddHostedService<Operations.Switching.StorageOperationsResumer>();
        _ = services.AddHostedService<Operations.Switching.OperationsSwitchLiveUpdates>();
        // (Tell the pages over their live connections: the operations that run, the selection, the archives being made, the uploaded
        // archives being unzipped)
        _ = services.AddHostedService<Operations.OperationsLiveUpdates>();
        _ = services.AddSingleton<Operations.OperationNotifications>();
        _ = services.AddHostedService(provider => provider.GetRequiredService<Operations.OperationNotifications>());
        _ = services.AddHostedService<SelectionLiveUpdates>();
        _ = services.AddHostedService<ArchiveLiveUpdates>();
        _ = services.AddHostedService<UploadUnzipLiveUpdates>();
        services.TryAddSingleton<Operations.OperationTexts>();
        _ = services.AddScoped<ClearStaleUploadsJob>();
        _ = services.AddSingleton<PreparedArchives>();
        _ = services.AddScoped<ClearStaleArchivesJob>();

        // The parts every page has. Their texts are the site's to replace (registered before or after this, see ToolbarTexts)
        services.TryAddSingleton<ToolbarTexts>();
        services.TryAddSingleton<BreadcrumbTexts>();
        services.TryAddSingleton<RenameTexts>();
        services.TryAddSingleton<CreateTexts>();
        services.TryAddSingleton<CreateOtherTexts>();
        services.TryAddSingleton<ToastTexts>();
        services.TryAddSingleton<SelectionTexts>();
        services.TryAddSingleton<PinTexts>();
        services.TryAddSingleton<SelectedRedirects.SelectedRedirectTexts>();
        services.TryAddSingleton<UploadTexts>();
        services.TryAddSingleton<TransferTexts>();
        services.TryAddSingleton<ArchiveTexts>();
        services.TryAddSingleton<OwnFileChoices.OwnFileTexts>();
        services.TryAddSingleton<BusyTexts>();
        services.TryAddSingleton<Loading.LoadingTexts>();
        services.TryAddSingleton<ProgressTexts>();
        services.TryAddSingleton<DocumentedPropertiesTexts>();
        _ = services.AddSingleton<DescribedJsons>().AddFragment<DocumentedPropertiesFragment>();
        _ = services.AddSingleton<ToolbarButtons>();
        _ = services.AddSingleton<NewEntryCreator>().AddSingleton<ListCreator>().AddSingleton<RedirectCreator>();
        _ = services.AddComponentStyles(_Toolbar.Styles, _Breadcrumb.Styles, _RenameInput.Styles, _Toasts.Styles,
            _SelectionBar.Styles, _DocumentedProperties.Styles, _Upload.Styles, _BusyOverlay.Styles, Operations._EntriesInWork.Styles);

        // The dialogs that are fetched when they are opened
        _ = services
            .AddFragment<ArchiveDialog>()
            .AddFragment<SelectionDeleteDialog>()
            .AddFragment<UploadDialog>()
            .AddFragment<CreateOtherDialog>()
            .AddFragment<UploadResumeDialog>()
            .AddFragment<Operations.OperationsDialog>();
        _ = services.AddSingleton<Operations.OperationsForPages>();

        return services
            .AddEntryAction<SelectionHandler>()
            .AddEntryAction<TransferHandler>()
            .AddEntryAction<PinHandler>()
            .AddEntryAction<UnpinHandler>()
            .AddEntryAction<DownloadHandler>()
            .AddEntryAction<ArchiveHandler>()
            .AddEntryAction<UploadHandler>()
            .AddEntryAction<PieceHashesHandler>()
            .AddEntryAction<Operations.OperationsHandler>()
            .AddEntryAction<CreateHandler>()
            .AddEntryAction<RenameHandler>()
            .AddEntryAction<DeleteHandler>();
    }
}
