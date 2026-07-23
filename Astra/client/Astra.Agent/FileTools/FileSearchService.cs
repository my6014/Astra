using System.IO;

namespace Astra.Agent.FileTools;

public class FileSearchService
{
    public List<FileInfo> Search(string keyword, string? rootDir = null, int maxResults = 20)
    {
        var results = new List<FileInfo>();
        rootDir ??= Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        if (!Directory.Exists(rootDir)) return results;

        try
        {
            foreach (var file in Directory.EnumerateFiles(rootDir, "*.*", SearchOption.AllDirectories))
            {
                if (file.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(new FileInfo(file));
                    if (results.Count >= maxResults) break;
                }
            }
        }
        catch
        {
        }

        return results;
    }

    public void OpenFile(string path)
    {
        if (File.Exists(path))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
    }
}
