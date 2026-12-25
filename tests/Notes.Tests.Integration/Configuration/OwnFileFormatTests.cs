using Microsoft.Extensions.DependencyInjection;
using Notes.Features.OwnFiles;

namespace Notes.Tests.Integration.Configuration;

public sealed class OwnFileFormatTests(NotesAppFactory app) : IntegrationTest(app)
{
    /// <summary>Without its format, files of an older version would only be brought up to date in memory, which nobody would notice.</summary>
    [Fact]
    public void Every_kind_of_own_file_besides_the_settings_has_its_format_registered()
        => Assert.Equal(OwnFile.All.Where(file => !file.IsSettings),
            App.Services.GetServices<OwnFileFormat>().Select(format => format.File));
}
