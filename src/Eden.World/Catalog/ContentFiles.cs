namespace Eden.World.Catalog;

internal static class ContentFiles
{
    internal static FileStream OpenRead(string relativePath) =>
        File.OpenRead(Path.Combine(AppContext.BaseDirectory, "content", relativePath));
}
