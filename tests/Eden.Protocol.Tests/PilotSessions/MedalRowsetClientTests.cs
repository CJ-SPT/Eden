using System.Diagnostics;
using System.Text;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Tests.PilotSessions;

public sealed class MedalRowsetClientTests
{
    [Fact]
    public async Task SignedLoginInstallsOptionalFilterRowsetDefaultWithoutChangingExplicitDefaults()
    {
        string login = Encoding.ASCII.GetString(BlueRead.Bytes(BlueMarshal.Decode(LoginClient.Expression)));
        Assert.Contains("get_filter_rowset_item", login);

        string path = Path.Combine(Path.GetTempPath(), "eden-medal-rowset-" + Guid.NewGuid().ToString("N"));
        try
        {
            byte[] expression = ClientExpression.Create("eden-medal-rowset-test", "Eden.Protocol.Characters.medal_rowset_client.py");
            await File.WriteAllBytesAsync(path, BlueRead.Bytes(BlueMarshal.Decode(expression)));
            ProcessStartInfo start = new("python") { RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "portrait-client-tests", "medal_rowset_client_test.py"));
            start.ArgumentList.Add(path);
            using var process = Process.Start(start)!;
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(30));
            await process.WaitForExitAsync(timeout.Token);
            Assert.True(process.ExitCode == 0, await output + await error);
            Assert.Contains("Medal rowset assertions passed", await output);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
