// Checks that a stuck sign-in face can't hold up an unlock: run on Windows or Wine with the output piped, the
// pipe has to close when this program ends, although the program it started is still asleep.
if (args is ["--pill"]) { File.WriteAllText("pill-started", ""); Thread.Sleep(8000); return 0; }
using var link = new FaceUnlock.PillLink();
Thread.Sleep(2500);
Console.WriteLine(File.Exists("pill-started") ? "started" : "FAIL: not started");
Environment.Exit(10);
return 0;
