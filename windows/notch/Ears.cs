using System.Globalization;
using System.Speech.Recognition;

namespace FaceUnlock.Notch;

/// <summary>Why nothing could be listened to.</summary>
enum Deaf { No, NoRecognizer, NoMicrophone, Failed }

/// <param name="Text">The words, or nothing if there was only quiet.</param>
/// <param name="Sure">How sure the recognizer is, from 0 to 1.</param>
readonly record struct Said(string Text, double Sure, Deaf Trouble = Deaf.No);

/// <summary>
/// One sentence from the microphone, with the speech recognition that is part of Windows (SAPI, through System.Speech).
/// It runs on this PC: nothing is sent anywhere, and nothing is kept. The microphone is only open between
/// <see cref="Listen"/> and the end of that sentence. Everything it calls back comes on other threads.
/// </summary>
sealed class Ears
{
    /// <summary>Quiet for this long at the start, and it stops.</summary>
    static readonly TimeSpan Silence = TimeSpan.FromSeconds(4);
    /// <summary>It never listens longer than this.</summary>
    static readonly TimeSpan Longest = TimeSpan.FromSeconds(10);

    readonly object _gate = new();
    SpeechRecognitionEngine? _engine;
    Timer? _cap;
    bool _over;

    /// <summary>The microphone is open: from now on it hears.</summary>
    public Action Ready = () => { };
    public Action<double> Level = _ => { };
    public Action<string> Words = _ => { };
    /// <summary>Once, unless it was stopped from outside.</summary>
    public Action<Said> Done = _ => { };

    /// <param name="people">Names from the settings.</param>
    /// <param name="apps">Names of apps, for "open …".</param>
    public void Listen(IReadOnlyList<string> people, IReadOnlyList<string> apps) => Task.Run(() =>
    {
        SpeechRecognitionEngine engine;
        try
        {
            var found = SpeechRecognitionEngine.InstalledRecognizers()
                .Where(r => r.Culture.TwoLetterISOLanguageName == "en")
                // The PC's own English first, then American.
                .OrderBy(r => r.Culture.Name == CultureInfo.CurrentUICulture.Name ? 0 : r.Culture.Name == "en-US" ? 1 : 2)
                .FirstOrDefault();
            if (found == null) { End(new("", 0, Deaf.NoRecognizer)); return; }
            engine = new SpeechRecognitionEngine(found);
        }
        // Where the speech part of Windows was taken out, it fails in one of several ways.
        catch (Exception) { End(new("", 0, Deaf.NoRecognizer)); return; }

        lock (_gate)
        {
            if (_over) { engine.Dispose(); return; }
            _engine = engine;
        }
        try
        {
            Load(engine, people, apps);
            try { engine.SetInputToDefaultAudioDevice(); }
            catch (Exception) { End(new("", 0, Deaf.NoMicrophone)); return; }
            engine.InitialSilenceTimeout = Silence;
            engine.BabbleTimeout = TimeSpan.FromSeconds(8);
            engine.EndSilenceTimeout = TimeSpan.FromSeconds(0.7);
            engine.EndSilenceTimeoutAmbiguous = TimeSpan.FromSeconds(0.9);
            engine.AudioLevelUpdated += (_, e) => { if (!_over) Level(e.AudioLevel / 100.0); };
            engine.SpeechHypothesized += (_, e) => { if (!_over) Words(e.Result.Text); };
            string rejected = "";
            engine.SpeechRecognitionRejected += (_, e) => rejected = e.Result.Text;
            engine.RecognizeCompleted += (_, e) =>
            {
                if (e.Error != null) End(new("", 0, Deaf.Failed));
                else if (e.Result is { } r) End(new(r.Text, r.Confidence));
                // Something was said, but nothing it could make sense of.
                else End(new(rejected, 0));
            };
            lock (_gate)
            {
                if (_over) return;
                _cap = new Timer(_ => End(new(rejected, 0)), null, Longest, Timeout.InfiniteTimeSpan);
                engine.RecognizeAsync(RecognizeMode.Single);
            }
            Ready();
        }
        catch (Exception) { End(new("", 0, Deaf.Failed)); }
    });

    static void Load(SpeechRecognitionEngine engine, IReadOnlyList<string> people, IReadOnlyList<string> apps)
    {
        var culture = engine.RecognizerInfo.Culture;
        void Add(params Choices[] parts)
        {
            var b = new GrammarBuilder { Culture = culture };
            foreach (var part in parts) b.Append(part);
            engine.LoadGrammar(new Grammar(b));
        }
        Choices Of(params string[] words) => new(words);
        Choices Count(int from, int to) => Of([.. Enumerable.Range(from, to - from + 1).Select(n => n.ToString(CultureInfo.InvariantCulture))]);

        // The sentences it knows. These are heard much better than free speech.
        Add(Of([.. Phrases.Listened().Distinct()]));
        Add(Of("set volume to", "set the volume to", "volume", "set brightness to", "set the brightness to", "brightness"), Count(0, 100));
        Add(Of("set a timer for", "start a timer for", "set timer for"), Count(1, 120), Of("seconds", "minutes", "hours", "minute", "hour"));
        var names = people.Select(p => p.Trim()).Where(p => p != "").Distinct().ToArray();
        // A name that the recognizer can't take must not stop the rest.
        if (names.Length > 0) try { Add(Of("call", "message", "start a discord call with", "start a call with", "open chat with"), Of(names)); } catch (Exception) { }
        var some = apps.Where(a => a.Length is > 1 and < 40).Distinct().Take(250).ToArray();
        if (some.Length > 0) try { Add(Of("open", "launch"), Of(some)); } catch (Exception) { }
        // Free speech, for reminders, notes, searches and names that aren't listed. It gives way to the sentences above.
        try { engine.LoadGrammar(new DictationGrammar { Weight = 0.4f }); }
        catch (Exception) { }
    }

    /// <summary>The first end counts. The microphone is let go of on another thread than the recognizer's own.</summary>
    void End(Said said)
    {
        if (Close()) Done(said);
    }

    /// <summary>Stops without a word about it.</summary>
    public void Stop() => Close();

    bool Close()
    {
        SpeechRecognitionEngine? engine;
        lock (_gate)
        {
            if (_over) return false;
            _over = true;
            engine = _engine;
            _engine = null;
            _cap?.Dispose();
        }
        if (engine != null)
            Task.Run(() =>
            {
                try { engine.RecognizeAsyncCancel(); engine.Dispose(); }
                catch (Exception) { }
            });
        return true;
    }
}
