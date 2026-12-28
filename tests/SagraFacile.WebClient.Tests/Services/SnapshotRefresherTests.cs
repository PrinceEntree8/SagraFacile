using SagraFacile.WebClient.Services;

namespace SagraFacile.WebClient.Tests.Services;

public class SnapshotRefresherTests
{
    [Fact]
    public async Task RefreshAsync_ChangeDuringLoad_LoadsAgain()
    {
        var loads = 0;
        var firstLoad = new TaskCompletionSource();
        using var refresher = new SnapshotRefresher(() => ++loads == 1 ? firstLoad.Task : Task.CompletedTask);

        var refresh = refresher.RefreshAsync();
        refresher.NotifyChanged();
        await refresher.RefreshAsync();
        Assert.Equal(1, loads);

        firstLoad.SetResult();
        await refresh;
        Assert.Equal(2, loads);
    }

    [Fact]
    public async Task RefreshAsync_FailedLoads_AreRetriedUntilOneSucceeds()
    {
        var loads = 0;
        var errors = 0;
        var succeeded = new TaskCompletionSource();
        using var refresher = new SnapshotRefresher(
            () =>
            {
                if (++loads < 4)
                    throw new HttpRequestException("offline");
                succeeded.SetResult();
                return Task.CompletedTask;
            },
            _ => errors++,
            _ => TimeSpan.FromMilliseconds(1));

        await refresher.RefreshAsync();
        await succeeded.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(4, loads);
        Assert.Equal(3, errors);
    }

    [Fact]
    public async Task Dispose_StopsRetrying()
    {
        var loads = 0;
        var refresher = new SnapshotRefresher(
            () => { loads++; throw new HttpRequestException("offline"); },
            retryDelay: _ => TimeSpan.FromMilliseconds(50));

        await refresher.RefreshAsync();
        refresher.Dispose();
        await Task.Delay(200);

        Assert.Equal(1, loads);
    }
}
