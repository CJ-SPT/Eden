namespace Eden.Protocol.Tests.Fixtures;

internal static class JsonFixture
{
    internal static FileStream Open(string fileName) => File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName));
}
