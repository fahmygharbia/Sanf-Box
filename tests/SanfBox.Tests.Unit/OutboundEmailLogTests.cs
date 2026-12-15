using SanfBox.Application.Email;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The sent-email log behind the line on the email settings screen. What it must never do is claim an
/// email left when the provider refused it.
/// </summary>
public sealed class OutboundEmailLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 21, 40, 0, TimeSpan.Zero);

    [Fact]
    public async Task AnAcceptedSendIsWrittenDownOnce()
    {
        var log = new FakeLog();
        var sender = new LoggedEmailSender(new FakeSender(true), log, new FixedTime(Now));

        var result = await sender.SendAsync(new EmailMessage("sara@sanfbox.com", "استعادة كلمة المرور", "<p>link</p>"), CancellationToken.None);

        Assert.True(result.Sent);
        var row = Assert.Single(log.Rows);
        Assert.Equal("sara@sanfbox.com", row.Recipient);
        Assert.Equal("استعادة كلمة المرور", row.Subject);
        Assert.Equal(Now, row.SentAt);
    }

    [Fact]
    public async Task ARefusedSendIsNotWrittenDown()
    {
        var log = new FakeLog();
        var sender = new LoggedEmailSender(new FakeSender(false), log, new FixedTime(Now));

        var result = await sender.SendAsync(new EmailMessage("sara@sanfbox.com", "استعادة كلمة المرور", "<p>link</p>"), CancellationToken.None);

        Assert.False(result.Sent);
        Assert.Empty(log.Rows);
    }

    [Fact]
    public async Task TheLatestRowIsTheNewestEmailThatLeft()
    {
        var log = new FakeLog();
        log.Rows.Add(new OutboundEmail("old@sanfbox.com", "قديم", Now.AddHours(-3)));
        log.Rows.Add(new OutboundEmail("sara@sanfbox.com", "جديد", Now));

        var latest = await log.LatestAsync(CancellationToken.None);

        Assert.NotNull(latest);
        Assert.Equal("sara@sanfbox.com", latest!.Recipient);
    }

    private sealed class FixedTime : TimeProvider
    {
        private readonly DateTimeOffset _now;

        public FixedTime(DateTimeOffset now) => _now = now;

        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class FakeSender : IEmailSender
    {
        private readonly bool _sent;

        public FakeSender(bool sent) => _sent = sent;

        public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken) =>
            Task.FromResult(new EmailSendResult(_sent, _sent ? null : "الإيميل ماتبعتش."));
    }

    private sealed class FakeLog : IOutboundEmailLog
    {
        public List<OutboundEmail> Rows { get; } = [];

        public Task RecordAsync(string recipient, string subject, DateTimeOffset sentAt, CancellationToken cancellationToken)
        {
            Rows.Add(new OutboundEmail(recipient, subject, sentAt));
            return Task.CompletedTask;
        }

        public Task<OutboundEmail?> LatestAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Rows.OrderByDescending(row => row.SentAt).FirstOrDefault());
    }
}
