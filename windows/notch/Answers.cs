using System.Diagnostics;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Helpers;
using Anthropic.Models.Beta.Messages;

namespace FaceUnlock.Notch;

/// <summary>
/// Short questions to Claude, with the person's own API key. What was said before goes along, so a next question can
/// build on it, until a new conversation is started.
/// </summary>
public sealed class Answers(string key, int model, string? address = null)
{
    public static readonly string[] Models = ["claude-opus-5-6", "claude-sonnet-5-6", "claude-haiku-5-5"];
    const string Manner = "You answer from a small panel at the top of someone's Windows screen. Answer directly in at most about 80 words, unless they ask for more. Write plain text: no Markdown, headings or tables. If you would need today's news or live data, say that you can't look things up here.";

    readonly AnthropicClient _claude = address == null ? new() { ApiKey = key, Timeout = TimeSpan.FromMinutes(2) } : new() { ApiKey = key, BaseUrl = address, MaxRetries = 0 };
    readonly List<BetaMessageParam> _said = [];

    /// <summary>Asks, and tells the answer so far each time there is more. Returns what went wrong, or null.</summary>
    public async Task<string?> Ask(string question, Action<string> sofar, CancellationToken gone)
    {
        int before = _said.Count;
        _said.Add(new BetaUserMessageParam { Content = question });
        try
        {
            var name = Models[Math.Clamp(model, 0, Models.Length - 1)];
            var ask = new MessageCreateParams
            {
                Model = name, MaxTokens = 16000, System = Manner, Messages = [.. _said],
                OutputConfig = new BetaOutputConfig { Effort = Effort.Low }
            };
            // When one model turns a question down, another that may answer it takes over. Haiku has no such stand-in.
            if (!name.Contains("haiku")) ask = ask with { Fallbacks = new Default(), Betas = ["server-side-fallback-2026-07-01"] };

            var whole = new BetaMessageContentAggregator();
            var text = new System.Text.StringBuilder();
            var told = Stopwatch.StartNew();
            await foreach (var e in _claude.Beta.Messages.CreateStreaming(ask, gone).CollectAsync(whole).WithCancellation(gone))
            {
                if (!e.TryPickContentBlockDelta(out var part) || !part.Delta.TryPickText(out var words)) continue;
                text.Append(words.Text);
                if (told.ElapsedMilliseconds < 70) continue;
                told.Restart();
                sofar(text.ToString());
            }
            var answer = whole.Message();
            if (answer.StopReason == BetaStopReason.Refusal) { Undo(); return "Claude can't help with that one"; }
            if (text.Length == 0) { Undo(); return "No answer came back. Try it again"; }
            sofar(text.ToString().Trim());
            // It goes back exactly as it came, thinking included, or Claude wouldn't accept the next question.
            _said.Add(new BetaAssistantMessageParam { Content = answer.Content.Select(b => new BetaContentBlockParam(b.Json)).ToList() });
            return null;
        }
        catch (OperationCanceledException) when (gone.IsCancellationRequested) { Undo(); return ""; }
        catch (OperationCanceledException) { Undo(); return "Claude took too long. Try it again"; }
        catch (AnthropicUnauthorizedException) { Undo(); return "The API key isn't right. Paste it again in the settings"; }
        catch (AnthropicForbiddenException) { Undo(); return "This API key isn't allowed to do that"; }
        catch (AnthropicRateLimitException) { Undo(); return "Too many questions at once. Wait a moment"; }
        catch (AnthropicBadRequestException e) { Undo(); return e.Message.Contains("credit balance", StringComparison.OrdinalIgnoreCase) ? "There is no credit left on your API account" : "Claude didn't accept that question"; }
        catch (AnthropicIOException) { Undo(); return "Can't reach Claude. Is this PC online?"; }
        catch (AnthropicServiceException) { Undo(); return "Claude is busy. Try it again in a moment"; }
        catch (Exception e) when (e is HttpRequestException or IOException or AnthropicException) { Undo(); return "Something went wrong. Try it again"; }

        void Undo() => _said.RemoveRange(before, _said.Count - before);
    }
}
