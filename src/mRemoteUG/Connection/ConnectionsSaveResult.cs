namespace mRemoteUG.Connection;

/// <summary>
/// What a call to <see cref="ConnectionsService.SaveConnections(bool)"/> did, so a caller can tell a
/// save that wrote the file from one that did not, and why not.
/// </summary>
public enum ConnectionsSaveResult
{
    /// <summary>The file was written.</summary>
    Saved,

    /// <summary>
    /// Writing the file failed. The user has been told (or, for a failure that keeps recurring,
    /// the log has), so a caller only has to stop what depended on the save.
    /// </summary>
    Failed,

    /// <summary>
    /// Nothing was written because there was nothing to save to: no connections file is loaded,
    /// or there is no model. Not a failure.
    /// </summary>
    Skipped,

    /// <summary>
    /// The save was put off until the batch of saves in progress ends
    /// (<see cref="ConnectionsService.BatchedSavingContext"/>). Nothing is written yet.
    /// </summary>
    Deferred,
}
