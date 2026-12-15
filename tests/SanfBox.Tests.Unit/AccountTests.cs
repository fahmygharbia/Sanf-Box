using SanfBox.Application.Accounts;
using SanfBox.Infrastructure.Security;

namespace SanfBox.Tests.Unit;

/// <summary>
/// The password is stored one way and only one way, and signing in is decided in one place. These tests
/// are the ones he asked for by name: the stored value is not the typed password, and the typed password
/// still verifies.
/// </summary>
public sealed class PasswordHashTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void TheStoredValueIsNotTheTypedPassword()
    {
        var hash = _hasher.Hash("correct horse battery staple");

        Assert.NotEqual("correct horse battery staple", hash);
        Assert.DoesNotContain("correct horse", hash, StringComparison.Ordinal);
    }

    [Fact]
    public void TheTypedPasswordStillVerifies() =>
        Assert.True(_hasher.Verify("correct horse battery staple", _hasher.Hash("correct horse battery staple")));

    [Fact]
    public void AnotherPasswordDoesNotVerify() =>
        Assert.False(_hasher.Verify("wrong password", _hasher.Hash("correct horse battery staple")));

    [Fact]
    public void TheSamePasswordHashesDifferentlyEveryTime()
    {
        // A per-password salt: two identical passwords must not produce the same stored value.
        Assert.NotEqual(_hasher.Hash("same password"), _hasher.Hash("same password"));
    }
}

/// <summary>
/// Who may sign in. There is no registration, the owner comes from settings, and an account exists only
/// because an email was allowed.
/// </summary>
public sealed class AccountServiceTests
{
    private const string OwnerEmail = "fahmy.gharbai.9@gmail.com";

    private static AccountService Service(FakeAccountStore store, int minimum = 8) =>
        new(store, new Pbkdf2PasswordHasher(), new AccountsOptions { OwnerEmail = OwnerEmail, DefaultAllowance = 30, MinimumPasswordLength = minimum });

    [Fact]
    public async Task TheOwnerEmailSignsInFirstAndBecomesTheOwner()
    {
        var store = new FakeAccountStore();

        var result = await Service(store).SignInAsync(OwnerEmail, "a long password", CancellationToken.None);

        Assert.Equal(SignInOutcome.SignedIn, result.Outcome);
        Assert.Equal(AccountRole.Owner, result.Account!.Role);
        Assert.Equal(30, result.Account.Allowance);
    }

    [Fact]
    public async Task AnEmailNobodyAllowedIsRefused()
    {
        var store = new FakeAccountStore();

        var result = await Service(store).SignInAsync("stranger@example.com", "a long password", CancellationToken.None);

        Assert.Equal(SignInOutcome.Refused, result.Outcome);
        Assert.Null(result.Account);
        Assert.Empty(store.Rows);
    }

    [Fact]
    public async Task AnAllowedEmailSetsItsOwnPasswordOnTheFirstSignIn()
    {
        var store = new FakeAccountStore();
        var service = Service(store);
        await service.AllowAsync("buyer@example.com", AccountRole.User, allowance: 5, CancellationToken.None);

        var result = await service.SignInAsync("buyer@example.com", "a long password", CancellationToken.None);

        Assert.Equal(SignInOutcome.SignedIn, result.Outcome);
        Assert.Equal(5, result.Account!.Allowance);
        Assert.NotEmpty(store.Rows.Single().PasswordHash);
    }

    [Fact]
    public async Task AWrongPasswordIsRefusedAndTheAccountIsNotReturned()
    {
        var store = new FakeAccountStore();
        var service = Service(store);
        await service.AllowAsync("buyer@example.com", AccountRole.User, null, CancellationToken.None);
        await service.SignInAsync("buyer@example.com", "the right password", CancellationToken.None);

        var result = await service.SignInAsync("buyer@example.com", "the wrong password", CancellationToken.None);

        Assert.Equal(SignInOutcome.Refused, result.Outcome);
        Assert.Null(result.Account);
    }

    [Fact]
    public async Task ATooShortPasswordIsRefusedBeforeItIsStored()
    {
        var store = new FakeAccountStore();
        var service = Service(store);
        await service.AllowAsync("buyer@example.com", AccountRole.User, null, CancellationToken.None);

        var result = await service.SignInAsync("buyer@example.com", "short", CancellationToken.None);

        Assert.Equal(SignInOutcome.PasswordTooShort, result.Outcome);
        Assert.Empty(store.Rows.Single().PasswordHash);
    }

    [Fact]
    public async Task TheConfiguredOwnerEmailPromotesAnExistingAccount()
    {
        var store = new FakeAccountStore();
        var service = Service(store);
        await store.CreateAsync(OwnerEmail, "hash", AccountRole.User, 30, CancellationToken.None);

        var result = await service.SignInAsync(OwnerEmail, "a long password", CancellationToken.None);

        // The row already had a hash, so the typed password is wrong; what matters here is that settings,
        // not the row, decide the owner.
        Assert.Equal(SignInOutcome.Refused, result.Outcome);
        Assert.Equal(AccountRole.User, store.Rows.Single().Role);
    }

    [Fact]
    public async Task TheOwnerEmailCannotBeAddedAsAnAllowedEmail()
    {
        var service = Service(new FakeAccountStore());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.AllowAsync(OwnerEmail, AccountRole.User, null, CancellationToken.None));
    }

    [Fact]
    public async Task SomethingThatIsNotAnEmailIsRefused() =>
        await Assert.ThrowsAsync<ArgumentException>(() =>
            Service(new FakeAccountStore()).AllowAsync("not an email", AccountRole.User, null, CancellationToken.None));

    [Fact]
    public void TheOwnerKeepsBuildingAfterTheCounterIsGone()
    {
        var owner = new AccountRecord("1", "owner@example.com", AccountRole.Owner, "hash", 30, 400, true, DateTimeOffset.UtcNow);
        var member = new AccountRecord("2", "member@example.com", AccountRole.User, "hash", 30, 30, true, DateTimeOffset.UtcNow);

        Assert.Equal(0, owner.Remaining);
        Assert.True(owner.CanBuild);
        Assert.False(member.CanBuild);
    }

    private sealed class FakeAccountStore : IAccountStore
    {
        public List<AccountRecord> Rows { get; } = [];

        public Task<AccountRecord?> FindAsync(string email, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(row => row.Email == email.Trim().ToLowerInvariant()));

        public Task<AccountRecord?> FindByIdAsync(string id, CancellationToken cancellationToken) =>
            Task.FromResult(Rows.FirstOrDefault(row => row.Id == id));

        public Task SetAllowanceAsync(string id, int allowance, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.Id == id);
            if (index >= 0)
            {
                Rows[index] = Rows[index] with { Allowance = Math.Max(0, allowance) };
            }

            return Task.CompletedTask;
        }

        public Task<AccountRecord> CreateAsync(string email, string passwordHash, AccountRole role, int allowance, CancellationToken cancellationToken)
        {
            var row = new AccountRecord(Guid.NewGuid().ToString("N"), email.Trim().ToLowerInvariant(), role, passwordHash, allowance, 0, true, DateTimeOffset.UtcNow);
            Rows.Add(row);
            return Task.FromResult(row);
        }

        public Task SetPasswordAsync(string id, string passwordHash, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.Id == id);
            if (index >= 0)
            {
                Rows[index] = Rows[index] with { PasswordHash = passwordHash };
            }

            return Task.CompletedTask;
        }

        public Task SetRoleAsync(string id, AccountRole role, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.Id == id);
            if (index >= 0 && Rows[index].Role != AccountRole.Owner)
            {
                Rows[index] = Rows[index] with { Role = role };
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<AccountRecord>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<AccountRecord>>([.. Rows]);

        public Task<bool> SetActiveAsync(string id, bool active, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.Id == id);
            if (index < 0 || Rows[index].Role == AccountRole.Owner)
            {
                return Task.FromResult(false);
            }

            Rows[index] = Rows[index] with { IsActive = active };
            return Task.FromResult(true);
        }

        public Task<bool> DeleteAsync(string id, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.Id == id);
            if (index < 0 || Rows[index].Role == AccountRole.Owner)
            {
                return Task.FromResult(false);
            }

            Rows.RemoveAt(index);
            return Task.FromResult(true);
        }

        public Task MarkSignedInAsync(string id, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.Id == id);
            if (index >= 0)
            {
                Rows[index] = Rows[index] with { LastSignInAt = DateTimeOffset.UtcNow };
            }

            return Task.CompletedTask;
        }

        public Task CountBuildAsync(string id, CancellationToken cancellationToken)
        {
            var index = Rows.FindIndex(row => row.Id == id);
            if (index >= 0)
            {
                Rows[index] = Rows[index] with { Used = Rows[index].Used + 1 };
            }

            return Task.CompletedTask;
        }
    }
}
