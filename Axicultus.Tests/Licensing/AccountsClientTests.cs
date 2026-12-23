using System;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Axicultus.Licensing;
using FluentAssertions;
using Xunit;

namespace Axicultus.Wpf.Tests.Licensing;

/// <summary>The three calls against a loopback stand-in that answers as docs/accounts-api.md of the service says.</summary>
public sealed class AccountsClientTests : IAsyncLifetime
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private static readonly string[] Hardware = ["hash-board", "hash-disk", "hash-os"];

    private const string SignInBody =
        """{"token":"session-token-1","expires_at":"2027-02-14T08:00:00.123456Z","member_id":"0196f1c8-0000-7000-8000-00000000000a","church_id":"0196f1c8-0000-7000-8000-000000000001","role":"broadcast","hardware_salt":"salt-of-the-church"}""";
    private const string RegisterBody =
        """{"device_id":"0196f1c8-0000-7000-8000-000000000002","device_token":"device-token-1","licence":"payload.signature","server_time":1800000000,"expires_at":1801814400}""";
    private const string RenewBody = """{"licence":"payload.signature","server_time":1800000000,"expires_at":1801814400}""";
    private const string DeviceId = "0196f1c8-0000-7000-8000-000000000002";

    private readonly HttpClient _http = new();
    private StandInServer _server = null!;
    private AccountsClient _client = null!;

    public async Task InitializeAsync()
    {
        _server = await StandInServer.StartAsync();
        _client = new AccountsClient(_http, _server.Address);
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _server.DisposeAsync();
    }

    private void Answers(int status, string body) => _server.Answer = _ => new StandInServer.Reply(status, body);

    private static string Error(string code) => $$"""{"error":"{{code}}"}""";

    // ---- the three successes ----

    [Fact]
    public async Task SignIn_SendsAddressAndPasswordAndReadsTheAnswer()
    {
        Answers(200, SignInBody);

        var result = await _client.SignInAsync("booth@example.org", "a long password", Limit);

        result.Outcome.Should().Be(AccountsOutcome.Success);
        result.Ok.Should().BeTrue();
        result.Status.Should().Be(200);
        result.ErrorCode.Should().BeNull();
        result.Value!.Token.Should().Be("session-token-1");
        result.Value.HardwareSalt.Should().Be("salt-of-the-church");
        result.Value.Role.Should().Be("broadcast");
        result.Value.MemberId.Should().Be("0196f1c8-0000-7000-8000-00000000000a");
        result.Value.ChurchId.Should().Be("0196f1c8-0000-7000-8000-000000000001");
        // Text with microseconds here, not a number as in the device answers.
        result.Value.ExpiresAt.Should().Be(new DateTimeOffset(2027, 2, 14, 8, 0, 0, TimeSpan.Zero).AddTicks(1_234_560));

        var seen = _server.Requests.Should().ContainSingle().Subject;
        seen.Method.Should().Be("POST");
        seen.Path.Should().Be("/v1/sessions");
        seen.Authorization.Should().BeNull();
        seen.ContentType.Should().Be("application/json");
        var body = JsonNode.Parse(seen.Body)!.AsObject();
        body.Select(field => field.Key).Should().BeEquivalentTo("email", "password");
        ((string)body["email"]!).Should().Be("booth@example.org");
        ((string)body["password"]!).Should().Be("a long password");
    }

    [Theory]
    [InlineData(201)] // a new PC
    [InlineData(200)] // this PC was known: the same place, a new token
    public async Task Register_SendsTheSessionTokenNameAndHashesAndReadsTheAnswer(int status)
    {
        Answers(status, RegisterBody);

        // A name in Korean letters, as a church will give one: it must arrive as it was typed.
        const string name = "\uBC29\uC1A1\uC2E4 PC";
        var result = await _client.RegisterAsync("session-token-1", name, Hardware, Limit);

        result.Outcome.Should().Be(AccountsOutcome.Success);
        result.Status.Should().Be(status);
        result.Value.Should().Be(new DeviceRegistered("0196f1c8-0000-7000-8000-000000000002", "device-token-1",
            "payload.signature", 1_800_000_000, 1_801_814_400));

        var seen = _server.Requests.Should().ContainSingle().Subject;
        seen.Method.Should().Be("POST");
        seen.Path.Should().Be("/v1/devices");
        seen.Authorization.Should().Be("Bearer session-token-1");
        seen.ContentType.Should().Be("application/json");
        var body = JsonNode.Parse(seen.Body)!.AsObject();
        body.Select(field => field.Key).Should().BeEquivalentTo("name", "hardware");
        ((string)body["name"]!).Should().Be(name);
        body["hardware"]!.AsArray().Select(hash => (string)hash!).Should().Equal(Hardware);
    }

    [Fact]
    public async Task Renew_SendsTheDeviceTokenAndHashesToTheDevicesAddress()
    {
        Answers(200, RenewBody);

        var result = await _client.RenewAsync(DeviceId, "device-token-1", Hardware, Limit);

        result.Outcome.Should().Be(AccountsOutcome.Success);
        result.Value.Should().Be(new LicenceRenewed("payload.signature", 1_800_000_000, 1_801_814_400));

        var seen = _server.Requests.Should().ContainSingle().Subject;
        seen.Method.Should().Be("POST");
        seen.Path.Should().Be($"/v1/devices/{DeviceId}/licence");
        seen.Authorization.Should().Be("Bearer device-token-1");
        var body = JsonNode.Parse(seen.Body)!.AsObject();
        body.Select(field => field.Key).Should().BeEquivalentTo("hardware");
        body["hardware"]!.AsArray().Select(hash => (string)hash!).Should().Equal(Hardware);
    }

    [Theory]
    [InlineData("..")] // would send to /base/v1/licence
    [InlineData(".")] // would send to /base/v1/devices/licence
    [InlineData("../sessions?x=1#")]
    [InlineData("id")]
    [InlineData("0196f1c8-0000-7000-8000-00000000000")] // one digit short
    [InlineData("")]
    [InlineData(null)]
    public async Task ADeviceIdThatIsNoUuidIsNotSent(string? deviceId)
    {
        Answers(200, RenewBody);
        var client = new AccountsClient(_http, new Uri(_server.Address, "base/"));

        var result = await client.RenewAsync(deviceId!, "device-token-1", Hardware, Limit);

        result.Should().Be(new AccountsResult<LicenceRenewed>(AccountsOutcome.NoAnswer, null, null, 0));
        _server.Requests.Should().BeEmpty("the id comes from a plain file and must not choose the address");
    }

    [Theory]
    [InlineData("0196F1C8-0000-7000-8000-000000000002")]
    [InlineData("{0196f1c8-0000-7000-8000-000000000002}")]
    [InlineData("0196f1c8000070008000000000000002")]
    public async Task ADeviceIdIsSentInTheOneFormOfTheService(string deviceId)
    {
        Answers(200, RenewBody);

        (await _client.RenewAsync(deviceId, "device-token-1", Hardware, Limit)).Ok.Should().BeTrue();

        _server.Requests.Single().Path.Should().Be($"/v1/devices/{DeviceId}/licence");
    }

    [Theory]
    [InlineData("accounts/api")]
    [InlineData("accounts/api/")]
    [InlineData("accounts/api?x=1")] // the query would take the place of "api"
    [InlineData("accounts/api#part")]
    [InlineData("accounts/api/?x=1#part")]
    public async Task ABaseAddressWithAPathKeepsItsPath(string path)
    {
        Answers(200, RenewBody);
        var client = new AccountsClient(_http, new Uri(_server.Address, path));

        (await client.RenewAsync(DeviceId, "token", Hardware, Limit)).Ok.Should().BeTrue();

        _server.Requests.Single().Path.Should().Be($"/accounts/api/v1/devices/{DeviceId}/licence");
    }

    // ---- where nothing is sent ----

    /// <summary>Counts what would leave the PC; nothing does.</summary>
    private sealed class NoNetwork : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.AbsolutePath.EndsWith("/licence") ? RenewBody : SignInBody),
            });
        }
    }

    [Theory]
    [InlineData("http://accounts.example.org/")]
    [InlineData("http://192.0.2.1:8080/accounts/")]
    [InlineData("ftp://accounts.example.org/")]
    public async Task NothingIsSentToAnAddressThatIsNotHttpsAndNotThisPc(string address)
    {
        var network = new NoNetwork();
        using var http = new HttpClient(network);
        var client = new AccountsClient(http, new Uri(address));

        // The password and the tokens would travel as plain text.
        var signIn = await client.SignInAsync("booth@example.org", "a long password", Limit);
        var register = await client.RegisterAsync("session-token-1", "PC", Hardware, Limit);
        var renew = await client.RenewAsync(DeviceId, "device-token-1", Hardware, Limit);

        signIn.Should().Be(new AccountsResult<SignedIn>(AccountsOutcome.NoAnswer, null, null, 0));
        register.Should().Be(new AccountsResult<DeviceRegistered>(AccountsOutcome.NoAnswer, null, null, 0));
        renew.Should().Be(new AccountsResult<LicenceRenewed>(AccountsOutcome.NoAnswer, null, null, 0));
        network.Requests.Should().Be(0);
    }

    [Theory]
    [InlineData("https://accounts.example.org/")]
    [InlineData("http://127.0.0.1:8080/")]
    [InlineData("http://localhost/")]
    [InlineData("http://[::1]/")]
    public async Task AnHttpsAddressAndThisPcItselfAreSentTo(string address)
    {
        var network = new NoNetwork();
        using var http = new HttpClient(network);
        var client = new AccountsClient(http, new Uri(address));

        (await client.SignInAsync("booth@example.org", "a long password", Limit)).Ok.Should().BeTrue();
        (await client.RenewAsync(DeviceId, "device-token-1", Hardware, Limit)).Ok.Should().BeTrue();

        network.Requests.Should().Be(2);
    }

    // ---- the refusals ----

    [Theory]
    [InlineData(401, "bad_credentials")]
    [InlineData(400, "body_invalid")]
    [InlineData(422, "body_invalid")]
    [InlineData(500, "internal")]
    public async Task SignIn_ARefusalIsAValueWithTheServersCode(int status, string code)
    {
        Answers(status, Error(code));

        var result = await _client.SignInAsync("booth@example.org", "a wrong password", Limit);

        result.Should().Be(new AccountsResult<SignedIn>(AccountsOutcome.Refused, null, code, status));
        result.Ok.Should().BeFalse();
    }

    [Theory]
    [InlineData(401, "not_signed_in")]
    [InlineData(400, "body_invalid")]
    [InlineData(413, "body_invalid")]
    [InlineData(415, "body_invalid")]
    [InlineData(422, "body_invalid")]
    [InlineData(403, "not_allowed")]
    [InlineData(422, "name_missing")]
    [InlineData(422, "name_too_long")]
    [InlineData(422, "name_invalid")]
    [InlineData(422, "hardware_invalid")]
    [InlineData(422, "hardware_too_few")]
    [InlineData(402, "no_subscription")]
    [InlineData(402, "subscription_ended")]
    [InlineData(409, "over_device_limit")]
    [InlineData(409, "device_limit")]
    [InlineData(500, "internal")]
    public async Task Register_ARefusalIsAValueWithTheServersCode(int status, string code)
    {
        Answers(status, Error(code));

        var result = await _client.RegisterAsync("session-token-1", "PC", Hardware, Limit);

        result.Should().Be(new AccountsResult<DeviceRegistered>(AccountsOutcome.Refused, null, code, status));
    }

    [Theory]
    [InlineData(404, "not_found")]
    [InlineData(400, "body_invalid")]
    [InlineData(422, "hardware_invalid")]
    [InlineData(422, "hardware_too_few")]
    [InlineData(401, "not_signed_in")]
    [InlineData(401, "device_unknown")]
    [InlineData(403, "hardware_mismatch")]
    [InlineData(402, "no_subscription")]
    [InlineData(402, "subscription_ended")]
    [InlineData(409, "over_device_limit")]
    [InlineData(500, "internal")]
    [InlineData(405, "method_not_allowed")]
    public async Task Renew_ARefusalIsAValueWithTheServersCode(int status, string code)
    {
        Answers(status, Error(code));

        var result = await _client.RenewAsync(DeviceId, "device-token-1", Hardware, Limit);

        result.Should().Be(new AccountsResult<LicenceRenewed>(AccountsOutcome.Refused, null, code, status));
    }

    [Fact]
    public async Task ACodeThisProgramDoesNotKnowIsStillARefusal()
    {
        Answers(409, Error("a_code_of_next_year_2"));

        var result = await _client.RenewAsync(DeviceId, "device-token-1", Hardware, Limit);

        result.Outcome.Should().Be(AccountsOutcome.Refused);
        result.ErrorCode.Should().Be("a_code_of_next_year_2");
    }

    // ---- no answer ----

    [Fact]
    public async Task AServerThatDoesNotAnswerWithinTheLimitIsNoAnswer()
    {
        _server.Answer = _ => new StandInServer.Reply(200, RenewBody, Hang: true);
        var watch = Stopwatch.StartNew();

        var signIn = await _client.SignInAsync("booth@example.org", "a long password", TimeSpan.FromMilliseconds(300));
        var register = await _client.RegisterAsync("session-token-1", "PC", Hardware, TimeSpan.FromMilliseconds(300));
        var renew = await _client.RenewAsync(DeviceId, "device-token-1", Hardware, TimeSpan.FromMilliseconds(300));

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(8), "each call gives up at its limit");
        signIn.Should().Be(new AccountsResult<SignedIn>(AccountsOutcome.NoAnswer, null, null, 0));
        register.Should().Be(new AccountsResult<DeviceRegistered>(AccountsOutcome.NoAnswer, null, null, 0));
        renew.Should().Be(new AccountsResult<LicenceRenewed>(AccountsOutcome.NoAnswer, null, null, 0));
        _server.Requests.Should().HaveCount(3, "the requests arrived; the answers did not");
    }

    [Fact]
    public async Task AServerThatSendsItsHeadersAndThenNothingIsNoAnswerWithinTheLimit()
    {
        _server.Answer = seen => new StandInServer.Reply(200, seen.Path == "/v1/sessions" ? SignInBody : RenewBody,
            HangAfterHead: true);
        // Were the reading of the body outside the limit, the calls would end with this and not at their limit.
        using var backstop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var watch = Stopwatch.StartNew();

        var signIn = await _client.SignInAsync("booth@example.org", "a long password", TimeSpan.FromMilliseconds(300), backstop.Token);
        var renew = await _client.RenewAsync(DeviceId, "device-token-1", Hardware, TimeSpan.FromMilliseconds(300), backstop.Token);

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(8), "the limit covers the reading of the body");
        // The status had come; the answer had not.
        signIn.Should().Be(new AccountsResult<SignedIn>(AccountsOutcome.NoAnswer, null, null, 200));
        renew.Should().Be(new AccountsResult<LicenceRenewed>(AccountsOutcome.NoAnswer, null, null, 200));
        _server.Requests.Should().HaveCount(2);
    }

    [Fact]
    public async Task AClosedPortIsNoAnswer()
    {
        var client = new AccountsClient(_http, StandInServer.ClosedAddress());

        (await client.SignInAsync("booth@example.org", "a long password", Limit))
            .Should().Be(new AccountsResult<SignedIn>(AccountsOutcome.NoAnswer, null, null, 0));
        (await client.RegisterAsync("session-token-1", "PC", Hardware, Limit)).Outcome.Should().Be(AccountsOutcome.NoAnswer);
        (await client.RenewAsync(DeviceId, "device-token-1", Hardware, Limit)).Outcome.Should().Be(AccountsOutcome.NoAnswer);
    }

    [Fact]
    public async Task ACallTheCallerCancelsIsNoAnswer()
    {
        Answers(200, RenewBody);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        var result = await _client.RenewAsync(DeviceId, "device-token-1", Hardware, Limit, cancelled.Token);

        result.Outcome.Should().Be(AccountsOutcome.NoAnswer);
    }

    [Theory]
    [InlineData(200, "<html><body>Sign in to this network</body></html>")]
    [InlineData(200, "")]
    [InlineData(200, "null")]
    [InlineData(200, "[]")]
    [InlineData(200, "{}")]
    [InlineData(200, """{"licence":"payload.signature","server_time":1800000000}""")] // a field is missing
    [InlineData(200, """{"licence":null,"server_time":1800000000,"expires_at":1801814400}""")]
    [InlineData(200, """{"licence":"","server_time":1800000000,"expires_at":1801814400}""")]
    [InlineData(200, """{"licence":"payload.signature","server_time":"2027-01-15T08:00:00Z","expires_at":1801814400}""")] // a time as text
    [InlineData(200, """{"error":"internal"}""")]
    [InlineData(502, "<html><body>Bad gateway</body></html>")]
    [InlineData(500, "")]
    [InlineData(403, "{}")]
    [InlineData(403, """{"error":null}""")]
    [InlineData(403, """{"error":""}""")]
    [InlineData(403, """{"error":"Access denied by the proxy."}""")] // not a code of the service
    [InlineData(403, """{"error":{"code":"hardware_mismatch"}}""")]
    public async Task ABodyThatIsNotTheExpectedJsonIsNoAnswer(int status, string body)
    {
        Answers(status, body);

        var result = await _client.RenewAsync(DeviceId, "device-token-1", Hardware, Limit);

        result.Should().Be(new AccountsResult<LicenceRenewed>(AccountsOutcome.NoAnswer, null, null, status));
    }

    [Theory]
    // expires_at as a number, as the device answers have it
    [InlineData("""{"token":"t","expires_at":1801814400,"member_id":"m","church_id":"c","role":"admin","hardware_salt":"s"}""")]
    [InlineData("""{"token":"t","expires_at":"2027-02-14T08:00:00Z","member_id":"m","church_id":"c","role":"admin"}""")] // no salt
    [InlineData("""{"token":"","expires_at":"2027-02-14T08:00:00Z","member_id":"m","church_id":"c","role":"admin","hardware_salt":"s"}""")]
    [InlineData("""{"token":"t","expires_at":"2027-02-14T08:00:00Z","member_id":"m","church_id":"c","role":"admin","hardware_salt":""}""")]
    // other names: the service writes snake_case
    [InlineData("""{"Token":"t","expiresAt":"2027-02-14T08:00:00Z","hardwareSalt":"s"}""")]
    public async Task SignIn_AnAnswerInAnotherFormIsNoAnswer(string body)
    {
        Answers(200, body);

        var result = await _client.SignInAsync("booth@example.org", "a long password", Limit);

        result.Should().Be(new AccountsResult<SignedIn>(AccountsOutcome.NoAnswer, null, null, 200));
    }

    [Fact]
    public async Task SignIn_AnEndOfSessionThatIsNoTimeIsLeftOut()
    {
        Answers(200, """{"token":"t","expires_at":"soon","hardware_salt":"s"}""");

        var result = await _client.SignInAsync("booth@example.org", "a long password", Limit);

        result.Ok.Should().BeTrue("the token and the salt are what the registration needs");
        result.Value!.ExpiresAt.Should().BeNull();
        result.Value.Role.Should().BeNull();
    }

    [Theory]
    [InlineData("""{"device_id":"d","device_token":"t","licence":"l","server_time":"1800000000","expires_at":1801814400}""")]
    [InlineData("""{"device_id":"d","device_token":"t","licence":"l","server_time":1800000000,"expires_at":"2027-02-05T08:00:00Z"}""")]
    [InlineData("""{"device_id":"d","licence":"l","server_time":1800000000,"expires_at":1801814400}""")]
    [InlineData("""{"device_id":"","device_token":"t","licence":"l","server_time":1800000000,"expires_at":1801814400}""")]
    [InlineData("""{"deviceId":"d","deviceToken":"t","licence":"l","serverTime":1800000000,"expiresAt":1801814400}""")]
    public async Task Register_AnAnswerInAnotherFormIsNoAnswer(string body)
    {
        Answers(201, body);

        var result = await _client.RegisterAsync("session-token-1", "PC", Hardware, Limit);

        result.Should().Be(new AccountsResult<DeviceRegistered>(AccountsOutcome.NoAnswer, null, null, 201));
    }

    [Fact]
    public async Task AnAnswerFarLargerThanTheServicesIsNoAnswer()
    {
        Answers(200, """{"licence":"payload.signature","server_time":1800000000,"expires_at":1801814400,"filler":" """
            + new string('x', 200_000) + "\"}");

        var result = await _client.RenewAsync(DeviceId, "device-token-1", Hardware, Limit);

        result.Outcome.Should().Be(AccountsOutcome.NoAnswer);
    }

    [Fact]
    public async Task ATokenThatCannotBeAHeaderIsNoAnswerAndNothingIsSent()
    {
        var result = await _client.RenewAsync(DeviceId, "two\r\nlines", Hardware, Limit);

        result.Should().Be(new AccountsResult<LicenceRenewed>(AccountsOutcome.NoAnswer, null, null, 0));
        _server.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task ThePrintedResultsHoldNoToken()
    {
        Answers(200, SignInBody);
        var signedIn = await _client.SignInAsync("booth@example.org", "a long password", Limit);
        Answers(201, RegisterBody);
        var registered = await _client.RegisterAsync("session-token-1", "PC", Hardware, Limit);

        (signedIn.ToString() + signedIn.Value).Should().NotContain("session-token-1").And.NotContain("salt-of-the-church");
        (registered.ToString() + registered.Value).Should().NotContain("device-token-1");
    }
}
