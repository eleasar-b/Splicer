namespace Samples.HostContracts;

/// <summary>Lets tests know that a request has reached the SlowApi sample's controller.</summary>
public static class SlowRequests
{
    /// <summary>Gets a semaphore that is released once for every request that has started.</summary>
    public static SemaphoreSlim Started { get; } = new(0);
}
