using Learning_C_.Services;

namespace Learning_C_.Tests
{
    // A1: адрес сервера берётся из appsettings.json рядом с exe,
    // а параметр --server в командной строке его перекрывает.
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
            // Значение по умолчанию работает, когда appsettings.json рядом с exe нет.
            // Сервер слушает порт из Kestrel:Endpoints в Chess.Server/appsettings.json.
            var defaults = new ClientSettings();

            Assert.Equal(7001, new Uri(defaults.ServerUrl).Port);
        }
    }
}
