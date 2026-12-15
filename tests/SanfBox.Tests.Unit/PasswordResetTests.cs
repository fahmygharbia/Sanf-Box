using SanfBox.Application.Accounts;
using SanfBox.Application.Email;
using SanfBox.Infrastructure.Security;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The forgotten-password cycle: a link that works once, never says who is on the list, and a missing
/// sender that is reported instead of pretending a message went out.
/// </summary>
public sealed class PasswordResetTests
{
    private const string Owner = "fahmy@sanfbox.com";
    private const string LinkBase = "https://sanfbox.test/reset";

    private static (PasswordResetService Service, FakeAccounts Accounts, FakeTokens Tokens, FakeSender Sender) Build(bool withSender = true)
    {
        var accounts = new FakeAccounts();
        var tokens = new FakeTokens();
        var sender = new FakeSender(withSender);
        var service = new PasswordResetService(
            accounts,
            tokens,
            new Pbkdf2PasswordHasher(),
            sender,
            new FakeTemplates(),
            new AccountsOptions { OwnerEmail = Owner, MinimumPasswordLength = 8, ResetLinkLifetimeHours = 2 });

        return (service, accounts, tokens, sender);
    }

    [Fact]
    public async Task AResetLinkIsSentToAnAllowedEmail()
    {
        var (service, accounts, tokens, sender) = Build();
        await accounts.CreateAsync(Owner, "hash", AccountRole.Owner, 30, CancellationToken.None);

        var result = await service.RequestAsync(Owner, LinkBase, DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.True(result.LinkCreated);
        Assert.Null(result.Failure);
        Assert.Single(tokens.Rows);
        Assert.Single(sender.Sent);
        Assert.Contains(LinkBase + "?token=", sender.Sent[0].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEmailThatIsNotAllowedGetsNoLinkAndNoDifferentAnswer()
    {
        var (service, _, tokens, sender) = Build();

        var result = await service.RequestAsync("stranger@example.com", LinkBase, DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.False(result.LinkCreated);
        Assert.Null(result.Failure);
        Assert.Empty(tokens.Rows);
        Assert.Empty(sender.Sent);
    }

    [Fact]
    public async Task AMissingSenderIsSaidPlainly()
    {
        var (service, accounts, _, _) = Build(withSender: false);
        await accounts.CreateAsync(Owner, "hash", AccountRole.Owner, 30, CancellationToken.None);

        var result = await service.RequestAsync(Owner, LinkBase, DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.True(result.LinkCreated);
        Assert.NotNull(result.Failure);
    }

    [Fact]
    public async Task TheLinkWorksOnce()
    {
        var (service, accounts, tokens, sender) = Build();
        await accounts.CreateAsync(Owner, "hash", AccountRole.Owner, 30, CancellationToken.None);
        await service.RequestAsync(Owner, LinkBase, DateTimeOffset.UtcNow, CancellationToken.None);
        var token = TokenFrom(sender.Sent[0].Body);

        Assert.Equal(ResetOutcome.Reset, await service.CompleteAsync(token, "a brand new password", DateTimeOffset.UtcNow, CancellationToken.None));
        Assert.Equal(ResetOutcome.LinkNotValid, await service.CompleteAsync(token, "another new password", DateTimeOffset.UtcNow, CancellationToken.None));
    }

    [Fact]
    public async Task AnExpiredLinkIsRefused()
    {
        var (service, accounts, _, sender) = Build();
        await accounts.CreateAsync(Owner, "hash", AccountRole.Owner, 30, CancellationToken.None);
        var now = DateTimeOffset.UtcNow;
        await service.RequestAsync(Owner, LinkBase, now, CancellationToken.None);
        var token = TokenFrom(sender.Sent[0].Body);

        Assert.Equal(ResetOutcome.LinkNotValid, await service.CompleteAsync(token, "a brand new password", now.AddHours(3), CancellationToken.None));
    }

    [Fact]
    public async Task AShortPasswordIsRefusedAndTheTokenIsStillSpent()
    {
        var (service, accounts, _, sender) = Build();
        await accounts.CreateAsync(Owner, "hash", AccountRole.Owner, 30, CancellationToken.None);
        await service.RequestAsync(Owner, LinkBase, DateTimeOffset.UtcNow, CancellationToken.None);
        var token = TokenFrom(sender.Sent[0].Body);

        Assert.Equal(ResetOutcome.PasswordTooShort, await service.CompleteAsync(token, "short", DateTimeOffset.UtcNow, CancellationToken.None));
        Assert.Equal(ResetOutcome.LinkNotValid, await service.CompleteAsync(token, "a brand new password", DateTimeOffset.UtcNow, CancellationToken.None));
    }

    private static string TokenFrom(string body)
    {
        var marker = "?token=";
        var start = body.IndexOf(marker, StringComparison.Ordinal) + marker.Length;
        var end = body.IndexOf('"', start);
        return body[start..end];
    }

    private sealed class FakeAccounts : IAccountStore
    {
        private readonly List<AccountRecord> _rows = [];

        public Task<AccountRecord?> FindAsync(string email, CancellationToken cancellationToken) =>
            Task.FromResult(_rows.FirstOrDefault(row => row.Email == email.Trim().ToLowerInvariant()));

        public Task<AccountRecord?> FindByIdAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult(_rows.FirstOrDefault(row => row.Id == id));

        public Task SetAllowanceAsync(string id, int allowance, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<AccountRecord> CreateAsync(string email, string passwordHash, AccountRole role, int allowance, CancellationToken cancellationToken)
        {
            var row = new AccountRecord(Guid.NewGuid().ToString("N"), email.Trim().ToLowerInvariant(), role, passwordHash, allowance, 0, true, DateTimeOffset.UtcNow);
            _rows.Add(row);
            return Task.FromResult(row);
        }

        public Task SetPasswordAsync(string id, string passwordHash, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SetRoleAsync(string id, AccountRole role, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<AccountRecord>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AccountRecord>>([.. _rows]);

        public Task<bool> SetActiveAsync(string id, bool active, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task MarkSignedInAsync(string id, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task CountBuildAsync(string id, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FakeTokens : IPasswordResetStore
    {
        public List<PasswordResetTokenRecord> Rows { get; } = [];

        public Task CreateAsync(string accountId, string tokenHash, DateTimeOffset expiresAt, CancellationToken cancellationToken)
        {
            Rows.Add(new PasswordResetTokenRecord(Guid.NewGuid().ToString("N"), accountId, tokenHash, expiresAt, null));
            return Task.CompletedTask;
        }

        public Task<string?> ConsumeAsync(string tokenHash, DateTimeOffset now, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.TokenHash == tokenHash && row.UsedAt is null && row.ExpiresAt > now);
            if (index < 0)
            {
                return Task.FromResult<string?>(null);
            }

            Rows[index] = Rows[index] with { UsedAt = now };
            return Task.FromResult<string?>(Rows[index].AccountId);
        }

        public Task ClearAsync(string accountId, CancellationToken cancellationToken)
        {
            for (var index = 0; index < Rows.Count; index++)
            {
                if (Rows[index].AccountId == accountId && Rows[index].UsedAt is null)
                {
                    Rows[index] = Rows[index] with { UsedAt = DateTimeOffset.UtcNow };
                }
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FakeSender : IEmailSender
    {
        private readonly bool _configured;

        public FakeSender(bool configured) => _configured = configured;

        public List<EmailMessage> Sent { get; } = [];

        public Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            if (!_configured)
            {
                return Task.FromResult(new EmailSendResult(false, "مفيش إيميل متظبط، فمفيش رسالة بتتبعت."));
            }

            Sent.Add(message);
            return Task.FromResult(new EmailSendResult(true, null));
        }
    }

    private sealed class FakeTemplates : IEmailTemplateStore
    {
        public Task<EmailTemplate> GetAsync(CancellationToken cancellationToken) => Task.FromResult(EmailTemplate.Default);

        public Task<EmailTemplate> SaveAsync(EmailTemplate template, CancellationToken cancellationToken) => Task.FromResult(template);
    }
}
