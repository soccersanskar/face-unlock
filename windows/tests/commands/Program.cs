// What is heard becomes a command, or nothing.   dotnet run --project tests/commands
using FaceUnlock.Notch;

int failed = 0, run = 0;
string[] people = ["Jonathan", "Maria Lopez", "Sam"];
void Is(string heard, Verb verb, string text = "", int number = 0)
{
    run++;
    var got = Phrases.Match(heard, people);
    if (got != new Command(verb, text, number)) { failed++; Console.WriteLine($"FAIL \"{heard}\": wanted {verb} '{text}' {number}, got {got}"); }
}
void All(Verb verb, params string[] heard) { foreach (var h in heard) Is(h, verb); }
void Nothing(params string[] heard)
{
    foreach (var h in heard) { run++; if (Phrases.Match(h, people) is { } got) { failed++; Console.WriteLine($"FAIL \"{h}\" should be nothing, got {got}"); } }
}

// ---- music ----
All(Verb.Play, "play", "Play my music", "play music", "Play the music.", "resume", "resume my music", "Resume the music", "unpause", "continue the video", "hey can you play my music please", "start the music", "put some music on");
All(Verb.Pause, "pause", "pause the music", "Pause my music", "stop the music", "pause it", "stop playing", "pause the video");
All(Verb.Next, "next", "next song", "Next track", "skip", "skip this song", "play the next song", "skip to the next track", "next one please");
All(Verb.Previous, "previous", "previous song", "last song", "play the previous track", "go back a song", "go back to the last song");
All(Verb.WhatPlays, "what's playing", "What is playing?", "what song is this", "what's this song", "whats playing");
All(Verb.ShuffleOn, "shuffle on", "turn on shuffle", "shuffle", "shuffle the music");
All(Verb.ShuffleOff, "shuffle off", "turn shuffle off");

// ---- sound and screen ----
All(Verb.VolumeUp, "volume up", "turn it up", "turn the volume up", "turn up the music", "louder", "make it louder", "increase the volume");
All(Verb.VolumeDown, "volume down", "turn it down", "quieter", "lower the volume", "turn down the sound");
All(Verb.Mute, "mute", "Mute the sound", "mute my computer", "turn off the sound", "be quiet");
All(Verb.Unmute, "unmute", "unmute the volume", "turn the sound back on", "sound on");
Is("set volume to 30", Verb.VolumeSet, number: 30);
Is("set the volume to thirty", Verb.VolumeSet, number: 30);
Is("volume 75 percent", Verb.VolumeSet, number: 75);
Is("volume to twenty five percent", Verb.VolumeSet, number: 25);
Is("Set volume to 100%.", Verb.VolumeSet, number: 100);
Is("set volume to a hundred", Verb.VolumeSet, number: 100);
Is("max volume", Verb.VolumeSet, number: 100);
Is("half volume", Verb.VolumeSet, number: 50);
Is("set volume to zero", Verb.VolumeSet, number: 0);
Nothing("set volume to 300", "set volume", "volume", "the volume is too loud today");
All(Verb.BrightnessUp, "brightness up", "brighter", "turn up the brightness", "make the screen brighter", "increase brightness");
All(Verb.BrightnessDown, "brightness down", "dimmer", "dim the screen", "turn the brightness down", "lower brightness");
Is("set brightness to 40", Verb.BrightnessSet, number: 40);
Is("brightness eighty percent", Verb.BrightnessSet, number: 80);

// ---- the notch ----
All(Verb.OpenNotch, "open notch", "open the notch", "show the notch");
All(Verb.CloseNotch, "close notch", "close the notch", "hide the notch", "close");
All(Verb.Cancel, "never mind", "cancel", "stop listening");
All(Verb.Help, "what can I say", "what can you do", "help");
All(Verb.OpenSettings, "open settings", "open notch settings", "open the notch settings", "show my settings", "Open Notch settings.");
Is("open widget settings", Verb.OpenSettings, "Widgets");
Is("open widgets settings", Verb.OpenSettings, "Widgets");
Is("open widgets", Verb.OpenSettings, "Widgets");
Is("open wallpapers", Verb.OpenSettings, "Wallpaper");
Is("show me the wallpapers", Verb.OpenSettings, "Wallpaper");
Is("open voice settings", Verb.OpenSettings, "Voice commands");
All(Verb.WindowsSettings, "open windows settings");
foreach (var (said, page) in new[] { ("open home", "home"), ("open music", "music"), ("open the calendar", "calendar"), ("show the weather page", "weather"), ("open timer", "timer"), ("open reminders", "timer"), ("open controls", "controls"),
    ("go to quick controls", "controls"), ("open my files", "files"), ("open the file shelf", "files"), ("open clipboard", "copy"), ("show clipboard history", "copy"), ("open my notes", "note"), ("open calculator", "calculator"), ("open mirror", "mirror"), ("open tools", "tools") })
    Is(said, Verb.OpenPage, page);

// ---- calendar and weather ----
All(Verb.Today, "what's on my calendar today", "What is on my calendar?", "what's on my calendar", "what do I have today", "do I have any meetings today", "what's my schedule today", "meetings today", "what's on today");
All(Verb.Tomorrow, "what's on my calendar tomorrow", "what do I have tomorrow", "what's my schedule for tomorrow", "any meetings tomorrow");
All(Verb.NextEvent, "what's next", "what is next on my calendar", "when is my next meeting", "what's my next event", "next meeting");
All(Verb.Join, "join the meeting", "join my next meeting");
All(Verb.Weather, "what's the weather", "weather", "how's the weather today", "what is the weather like", "what's the temperature", "how cold is it outside");
Is("show me the weather", Verb.OpenPage, "weather");
All(Verb.WeatherTomorrow, "what's the weather tomorrow", "weather tomorrow", "how is the weather going to be tomorrow", "tomorrow's weather");
All(Verb.Rain, "will it rain", "is it going to rain today", "do I need an umbrella");
All(Verb.Time, "what time is it", "what's the time");
All(Verb.Date, "what's the date", "what day is it", "what's today's date");
All(Verb.Battery, "battery level", "battery", "how much battery do I have", "how much battery is left", "what's my battery at");

// ---- copied things ----
foreach (var h in new[] { "copy the thing I just copied", "copy the last thing", "copy what I copied", "copy the last thing I copied", "copy that again", "copy the thing I copied" }) Is(h, Verb.CopyAgo, number: 1);
foreach (var h in new[] { "copy the thing I copied 2 copies ago", "copy what I copied two copies ago", "copy the thing I copied to copies ago", "copy what I copied 2 things ago", "copy the second to last thing", "copy the second last thing I copied", "copy the previous one", "copy the one before that" }) Is(h, Verb.CopyAgo, number: 2);
Is("copy what I copied 3 copies ago", Verb.CopyAgo, number: 3);
Is("copy the thing I copied five copies ago", Verb.CopyAgo, number: 5);
Is("copy the third to last thing", Verb.CopyAgo, number: 3);
All(Verb.CopyText, "copy text from the screen", "copy screen text");
Nothing("copy", "copy that", "I copied the wrong thing 2 copies ago", "copy what I copied 40 copies ago");

// ---- timer ----
Is("set a timer for 5 minutes", Verb.TimerSet, number: 300);
Is("set a timer for five minutes", Verb.TimerSet, number: 300);
Is("timer for 10 minutes", Verb.TimerSet, number: 600);
Is("start a 25 minute timer", Verb.TimerSet, number: 1500);
Is("10 minute timer", Verb.TimerSet, number: 600);
Is("set a timer for one hour", Verb.TimerSet, number: 3600);
Is("set a timer for an hour and a half", Verb.TimerSet, number: 5400);
Is("set a timer for one and a half hours", Verb.TimerSet, number: 5400);
Is("set a timer for half an hour", Verb.TimerSet, number: 1800);
Is("set a timer for 1 hour and 30 minutes", Verb.TimerSet, number: 5400);
Is("set a timer for 90 seconds", Verb.TimerSet, number: 90);
Is("set a timer for a minute", Verb.TimerSet, number: 60);
Is("set a timer for forty five minutes please", Verb.TimerSet, number: 2700);
Is("set a timer for 2 and a half minutes", Verb.TimerSet, number: 150);
Nothing("set a timer for 10 hours", "set a timer for 0 minutes", "set a timer for the eggs", "timer", "my timer broke");
All(Verb.TimerStart, "start the timer");
All(Verb.TimerStop, "stop the timer", "cancel my timer", "reset timer", "turn off the timer");
All(Verb.TimerPause, "pause the timer");
All(Verb.TimerResume, "resume the timer", "continue the timer");
All(Verb.TimerLeft, "how long is left", "how much time is left on my timer");
All(Verb.WatchStart, "start the stopwatch", "start a stop watch");
All(Verb.WatchStop, "stop the stopwatch");
All(Verb.WatchReset, "reset the stopwatch");
Is("remind me to call Mom at 5", Verb.Remind, "call Mom at 5");
Is("Remind me in twenty minutes to check the oven.", Verb.Remind, "in 20 minutes to check the oven");
Is("take a note buy milk", Verb.Note, "buy milk");
Is("write down that the code is on the door", Verb.Note, "that the code is on the door");
Is("search for invoices", Verb.Search, "invoices");

// ---- switches ----
All(Verb.WifiOn, "turn on Wi-Fi", "turn wifi on", "wi-fi on", "enable wifi", "switch on the wi fi");
All(Verb.WifiOff, "turn off Wi-Fi", "turn the wifi off", "wifi off", "disable wifi");
All(Verb.BluetoothOn, "turn on Bluetooth", "bluetooth on");
All(Verb.BluetoothOff, "turn off bluetooth", "turn bluetooth off", "disable blue tooth");
All(Verb.Dark, "dark mode", "turn on dark mode", "switch to dark mode", "turn off light mode");
All(Verb.Light, "light mode", "turn on light mode", "turn off dark mode");
All(Verb.FocusOn, "turn on focus mode", "focus mode", "focus on", "do not disturb", "turn on do not disturb", "don't disturb me");
All(Verb.FocusOff, "turn off focus mode", "focus off", "turn off do not disturb", "stop focus");
All(Verb.AirplaneOn, "turn on airplane mode", "airplane mode", "flight mode on");
All(Verb.AirplaneOff, "turn off airplane mode", "airplane mode off");
All(Verb.AwakeOn, "keep awake", "keep my computer awake", "turn on stay awake", "don't go to sleep");
All(Verb.AwakeOff, "turn off keep awake", "let the computer sleep");
All(Verb.NightLight, "night light", "turn on night light", "turn off night mode");
All(Verb.MicMute, "mute my mic", "mute the microphone", "mute me", "mic off", "turn off my microphone");
All(Verb.MicUnmute, "unmute my mic", "unmute microphone", "mic on", "turn on the mic");

// ---- actions ----
All(Verb.Screenshot, "take a screenshot", "screenshot", "take a screen shot");
All(Verb.Record, "record the screen", "record my screen", "start recording the screen", "start a screen recording");
All(Verb.StopRecord, "stop recording", "stop the screen recording");
All(Verb.PickColor, "pick a color", "pick a colour");
All(Verb.Lock, "lock", "lock the computer", "lock my PC", "lock the screen");
All(Verb.Sleep, "go to sleep", "sleep", "put the computer to sleep", "put my laptop into sleep mode");
All(Verb.ShowDesktop, "show desktop", "show my desktop", "minimize all windows", "minimise everything");
Is("open Spotify", Verb.OpenApp, "spotify");
Is("launch the calculator app", Verb.OpenApp, "calculator");
Is("open Visual Studio Code", Verb.OpenApp, "visual studio code");
All(Verb.Refused, "shut down", "shut down the computer", "restart", "restart my PC", "sign out", "log off", "empty the recycle bin", "turn the computer off", "empty the trash");

// ---- Discord ----
Is("call Jonathan", Verb.Call, "Jonathan");
Is("start a Discord call with Jonathan", Verb.Call, "Jonathan");
Is("start a Discord call with, for example, Jonathan".Replace(", for example,", ""), Verb.Call, "Jonathan");
Is("discord call with jonathon", Verb.Call, "Jonathan");
Is("call Maria on Discord", Verb.Call, "Maria Lopez");
Is("message Sam", Verb.Message, "Sam");
Is("send a message to Maria", Verb.Message, "Maria Lopez");
Is("open my chat with Jonathan", Verb.Message, "Jonathan");
Is("open Jonathan's chat", Verb.Message, "Jonathan");
Is("call Priya", Verb.Call, "Priya");
Is("call my brother", Verb.Call, "Brother");
Is("start a Discord call", Verb.Call);
All(Verb.OpenDiscord, "open discord", "launch Discord");
All(Verb.DiscordMute, "mute discord", "mute me on discord");
All(Verb.DiscordUnmute, "unmute discord");
All(Verb.Deafen, "deafen", "deafen me on discord");
All(Verb.Undeafen, "undeafen", "un deafen");
All(Verb.Leave, "leave the call", "hang up", "leave the discord call", "leave voice chat");

// ---- what only sounds a bit like a command does nothing ----
Nothing("", " ", "um", "hello", "yes", "no", "stop", "back", "the", "music", "I was playing some music yesterday", "did you pause the movie", "the next thing we need is milk", "what a mess",
    "the weather is nice", "I think it will be cold this winter whatever happens", "don't turn off the wifi", "why is the wifi off", "do not lock the computer", "don't shut down", "I locked the door",
    "call it a day", "call me later", "call them", "call 911", "call the whole thing off because it is too much", "message me when you're there", "turn it off", "turn on", "open", "open it", "open the door to the garage for the delivery man",
    "I need to set the table for five", "how are you", "tell me a joke", "play despacito", "what's the capital of France", "volume up and then down and then up", "mute the television in the kitchen", "battery staple horse", "screenshot of the year",
    "we should take a screenshot sometime", "he said next song was better", "sleep is important", "lock and load", "focus on your work");

// ---- what the settings and the recognizer list is understood ----
foreach (var (_, say) in Phrases.Help_) foreach (var one in say) { run++; if (Phrases.Match(one, people) == null) { failed++; Console.WriteLine($"FAIL listed in the settings but not understood: \"{one}\""); } }
foreach (var one in Phrases.Listened()) { run++; if (Phrases.Match(one, people) == null) { failed++; Console.WriteLine($"FAIL listened for but not understood: \"{one}\""); } }

// ---- people, spans, sureness, copies ----
void Check(string what, bool fine) { run++; if (!fine) { failed++; Console.WriteLine("FAIL " + what); } }
Check("two with the same first name are not guessed", Phrases.Person("alex", ["Alex Kim", "Alex Roe"]) == null);
Check("a short name isn't bent", Phrases.Person("pam", ["Sam"]) == null);
Check("locking needs more certainty than music", Phrases.Needed(Verb.Lock) > Phrases.Needed(Verb.Play) && Phrases.Needed(Verb.WifiOff) > Phrases.Needed(Verb.WifiOn));
var lately = new Lately();
foreach (var t in new[] { "a", "b", "c", "a", "", "  " }) lately.Add(t);
Check("the newest is first, a repeat moves up", lately.All.SequenceEqual(["a", "c", "b"]));
for (int i = 0; i < 30; i++) lately.Add("n" + i);
Check("only ten are kept", lately.All.Count == 10 && lately.All[0] == "n29");

Console.WriteLine(failed == 0 ? $"all {run} ok" : $"{failed} of {run} failed");
return failed;
