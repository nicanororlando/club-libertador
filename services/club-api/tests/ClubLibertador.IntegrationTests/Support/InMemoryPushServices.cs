using System.Collections.Concurrent;
using ClubLibertador.Api.Modules.Notifications.Features.Push;

namespace ClubLibertador.IntegrationTests.Support;

/// <summary>A stub of the push services: records every message and answers <see cref="PushOutcome.Delivered"/> unless told otherwise.</summary>
internal sealed class InMemoryPushServices : IPushSender
{
    private readonly ConcurrentQueue<(PushTarget Target, PushMessage Message)> _sent = new();
    private readonly ConcurrentDictionary<string, PushOutcome> _outcomes = new(StringComparer.Ordinal);

    public IReadOnlyList<(PushTarget Target, PushMessage Message)> Sent => [.. _sent];

    public IReadOnlyList<PushMessage> SentTo(string endpoint) => [.. _sent.Where(s => s.Target.Endpoint == endpoint).Select(s => s.Message)];

    /// <summary>Makes every later send to <paramref name="endpoint"/> answer <paramref name="outcome"/>.</summary>
    public void Answer(string endpoint, PushOutcome outcome) => _outcomes[endpoint] = outcome;

    public Task<PushOutcome> SendAsync(PushTarget target, PushMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        _sent.Enqueue((target, message));
        return Task.FromResult(_outcomes.TryGetValue(target.Endpoint, out var outcome) ? outcome : PushOutcome.Delivered);
    }
}
