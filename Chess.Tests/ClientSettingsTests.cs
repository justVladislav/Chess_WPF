using Chess.Wpf.Services;

namespace Chess.Tests
{
    // The server address comes from appsettings.json next to the exe,
    // and the --server command-line argument overrides it.
    public class ClientSettingsTests
    {
        [Fact]
        public void ServerArgument_OverridesFileAndDefault()
        {
            ClientSettings settings = ClientSettings.Load(
                ["--server", "http://192.168.1.20:7001/chess"]);

            Assert.Equal("http://192.168.1.20:7001/chess", settings.ServerUrl);
        }

        [Fact]
        public void ServerArgumentWithoutValue_IsIgnored()
        {
            ClientSettings withoutArgs = ClientSettings.Load([]);
            ClientSettings withEmptyFlag = ClientSettings.Load(["--server"]);

            Assert.Equal(withoutArgs.ServerUrl, withEmptyFlag.ServerUrl);
        }

        [Theory]
        [InlineData("ftp://example.com/chess")]
        [InlineData("localhost:7001/chess")]
        [InlineData("not a url")]
        public void NonHttpAddress_IsRejected(string url)
        {
            Assert.Throws<InvalidOperationException>(
                () => ClientSettings.Load(["--server", url]));
        }

        [Fact]
        public void DefaultAddress_MatchesServerPort()
        {
            // The default works when there is no appsettings.json next to the exe.
            // The server listens on the port from Kestrel:Endpoints in Chess.Server/appsettings.json.
            var defaults = new ClientSettings();

            Assert.Equal(7001, new Uri(defaults.ServerUrl).Port);
        }
    }
}
