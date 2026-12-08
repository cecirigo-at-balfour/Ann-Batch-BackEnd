using Service.Ann.Batch.Api.Common.Settings;

namespace Service.Ann.Batch.Api.Infrastructure.Services;

public class FileResolverService : IFileResolverService
{
    private readonly BatchSettings _batchSettings =
        AppSettingsAnn.AppSettings.BatchSettings;

    public (string files, DateTime?) ResolveFiles(
        string fo,
        string item)
    {
        var cleanFo = fo?.Trim() ?? string.Empty;
        var cleanItem = item?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(cleanFo))
            return (string.Empty, null);

        var directory = _batchSettings.DefaultDirectory;

        if (cleanItem.Contains(
            "GRETADLAB DGTL",
            StringComparison.OrdinalIgnoreCase))
        {
            directory = _batchSettings.AdLabDirectory;
        }
        else if (cleanItem.Contains(
            "GPERNCD DGT",
            StringComparison.OrdinalIgnoreCase))
        {
            directory = _batchSettings.PersonalNoteDirectory;
        }
        else if (cleanItem.Contains(
            "GPHOTO CON",
            StringComparison.OrdinalIgnoreCase))
        {
            directory = _batchSettings.ContAdLabDirectory;
        }

        if (string.IsNullOrWhiteSpace(directory))
            return (string.Empty, null);

        var matches = Directory.EnumerateFiles(directory)
            .Where(f => Path.GetFileName(f)
                .Contains(cleanFo, StringComparison.OrdinalIgnoreCase))
            .Select(f => new FileInfo(f))
            .OrderBy(f => f.CreationTime)
            .ToList();

        return (
            string.Join("; ",
            matches.Select(f => f.FullName)),
            matches.FirstOrDefault()?.CreationTime
        );
    }
    
}