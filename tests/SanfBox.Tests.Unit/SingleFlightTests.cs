using SanfBox.Application.Refresh;

namespace SanfBox.Tests.Unit;

/// <summary>
/// One pull per source, whoever asks. The expensive failure this prevents is two people opening the same supplier at the
/// same moment and paying for the same work twice.
/// </summary>
public sealed class SingleFlightTests
{
    [Fact]
    public async Task TwoCallersAtOnceShareOneRun()
    {
        var flight = new SingleFlight();
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var runs = 0;

        async Task<int> Work()
        {
            runs++;
            started.TrySetResult();
            await release.Task;
            return 42;
        }

        var first = flight.RunAsync("source-a", Work);
        await started.Task;
        var second = flight.RunAsync("source-a", Work);
        release.SetResult();

        Assert.Equal(42, (await first).Value);
        Assert.Equal(42, (await second).Value);
        Assert.Equal(1, runs);

        // Exactly one caller performed the work: the other joined it, so only the performer stores the reading.
        Assert.True((await first).Performed ^ (await second).Performed);
    }

    [Fact]
    public async Task DifferentSourcesDoNotWaitForEachOther()
    {
        var flight = new SingleFlight();
        var gate = new TaskCompletionSource();
        var runs = 0;

        var blocked = flight.RunAsync("source-a", async () =>
        {
            runs++;
            await gate.Task;
            return "a";
        });

        var free = await flight.RunAsync("source-b", () =>
        {
            runs++;
            return Task.FromResult("b");
        });

        Assert.Equal("b", free.Value);
        gate.SetResult();
        Assert.Equal("a", (await blocked).Value);
        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task AFinishedRunLetsTheNextOneStart()
    {
        var flight = new SingleFlight();
        var runs = 0;

        for (var index = 0; index < 3; index++)
        {
            var value = await flight.RunAsync("source-a", () =>
            {
                runs++;
                return Task.FromResult(runs);
            });

            Assert.Equal(index + 1, value.Value);
        }

        Assert.Equal(3, runs);
        Assert.Equal(0, flight.Running);
    }

    [Fact]
    public async Task AFailedRunIsSharedAndDoesNotPoisonTheKey()
    {
        var flight = new SingleFlight();
        var started = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        var runs = 0;

        async Task<int> Failing()
        {
            runs++;
            started.TrySetResult();
            await release.Task;
            throw new InvalidOperationException("the source refused the read");
        }

        var first = flight.RunAsync("source-a", Failing);
        await started.Task;
        var second = flight.RunAsync("source-a", Failing);
        release.SetResult();

        var firstOutcome = await first;
        var secondOutcome = await second;

        // The failure is the answer both callers receive, as a value with one owner, not an exception each of them catches.
        Assert.True(firstOutcome.Failed && secondOutcome.Failed);
        Assert.Same(firstOutcome.Failure, secondOutcome.Failure);
        Assert.IsType<InvalidOperationException>(firstOutcome.Failure);
        Assert.True(firstOutcome.Performed ^ secondOutcome.Performed);
        Assert.Equal(1, runs);
        Assert.Equal(0, flight.Running);

        // The key is free again: a later attempt is a new attempt, not the remembered failure.
        var third = await flight.RunAsync("source-a", () =>
        {
            runs++;
            return Task.FromResult(7);
        });

        Assert.Equal(7, third.Value);
        Assert.Equal(2, runs);
    }
}
