using OpenSSC.Services;

namespace OpenSSC.AppTests;

public class SystemLinksTests
{
    /// <summary>A file with the folder's name is in the way, so this stops before it would open a window.</summary>
    [Fact]
    public void A_folder_that_cannot_be_created_is_not_an_error_for_the_caller()
    {
        string file = Path.GetTempFileName();
        try { SystemLinks.OpenFolder(Path.Combine(file, "logs")); }
        finally { File.Delete(file); }
    }
}
