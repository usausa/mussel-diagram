namespace MusselDiagram;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

using MusselDiagram.Internal;

public sealed class ViewAttachmentTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    private readonly ViewAttachment attachment = new("attachPart");

    private string view = "first";

    [Fact]
    public async Task AViewThatChangesWhileTheScriptAttachesIsAttachedAfterwards()
    {
        var instance = new LateModule();
        var runtime = new LateRuntime { Module = { Hold = "attachPart", Returned = instance } };
        runtime.Import.SetResult(runtime.Module);

        var attaching = AttachAsync(runtime);
        view = "second";
        await AttachAsync(runtime).WaitAsync(Limit, Xunit.TestContext.Current.CancellationToken);
        var early = Attached(runtime);
        runtime.Module.Resume.SetResult();
        await attaching.WaitAsync(Limit, Xunit.TestContext.Current.CancellationToken);

        Assert.Equal(["first"], early);
        Assert.Equal(["first", "second"], Attached(runtime));
        Assert.Equal(["dispose"], instance.Calls);
    }

    [Fact]
    public async Task AFailedImportIsNotTriedAgain()
    {
        var runtime = new LateRuntime();
        runtime.Import.SetException(new JSException("The script is missing."));

        await Assert.ThrowsAsync<JSException>(() => AttachAsync(runtime));
        await AttachAsync(runtime);

        Assert.Empty(runtime.Module.Calls);
    }

    [Fact]
    public async Task NothingIsImportedAfterTheEnd()
    {
        var runtime = new LateRuntime();

        await attachment.DisposeAsync();
        await AttachAsync(runtime).WaitAsync(Limit, Xunit.TestContext.Current.CancellationToken);

        Assert.Empty(runtime.Module.Calls);
    }

    private static List<string> Attached(LateRuntime runtime) =>
        [.. runtime.Module.Arguments.Select(static x => ((ElementReference)x![1]!).Id)];

    private Task AttachAsync(LateRuntime runtime) =>
        attachment.AttachAsync(runtime, () => (new ElementReference("part"), new ElementReference(view)));
}
