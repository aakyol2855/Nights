namespace Nights.Hubs;

/// <summary>
/// Oda durumunu aynı anda tek çağrının değiştirmesini sağlar. Oyuncular aynı saniyede hamle yaptığında
/// listelerin bozulmasını ve puanların kaybolmasını önler. İç içe alınamaz.
/// </summary>
internal sealed class RoomGate
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task<IDisposable> EnterAsync()
    {
        await _semaphore.WaitAsync();
        return new Releaser(_semaphore);
    }

    private sealed class Releaser(SemaphoreSlim semaphore) : IDisposable
    {
        private SemaphoreSlim? _semaphore = semaphore;

        public void Dispose() => Interlocked.Exchange(ref _semaphore, null)?.Release();
    }
}
