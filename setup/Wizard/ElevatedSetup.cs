using System.Runtime.Versioning;
using System.Text;
using MultifariousInstaller.Setup.Install;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>What a setup tells the copy of itself it starts with administrator rights (TDD 5.4).</summary>
/// <param name="Language">The language chosen, by its <c>[Languages]</c> name, so it is not asked for again.</param>
/// <param name="Log">The log, for the two to write one.</param>
public sealed record SetupHandOver(string Language, LogHandOver Log);

/// <summary>
/// An installation for all users by someone without administrator rights takes two setups (TDD 5.4): the one the
/// person started, and the copy of itself it starts with those rights, which installs.  The first stays until the
/// second has ended and gives its exit code.  The two talk over a pipe the first makes.  The first tells the second
/// the language and hands it the log; after that the second asks the first to start a program, for the programs
/// that are to run as the person who started setup and not with administrator rights: a <c>[Run]</c> entry marked
/// <c>postinstall</c>, and what the script's code starts with <c>ExecAsOriginalUser</c>.  This is the first's side.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ElevatedSetup
{
    internal const int Layout = 1;
    internal const byte RunProgram = 1, ExecProgram = 2;

    /// <summary>
    /// The first setup's side: tells the second what it needs, then starts each program it is asked to, until the
    /// pipe is closed, which the second's end does.
    /// </summary>
    /// <param name="pipe">The pipe, with the second setup at its other end.</param>
    /// <param name="run">Starts a <c>[Run]</c> program; left out, <see cref="Installer.Start"/>.</param>
    /// <param name="exec">Starts a program for the script's code; left out, <see cref="SetupCodeHost.Start"/>.</param>
    public static void Serve(Stream pipe, SetupHandOver handOver, Func<ProgramToRun, ProgramStart>? run = null, CodeExec? exec = null)
    {
        try
        {
            using var writer = new BinaryWriter(pipe, Encoding.UTF8, leaveOpen: true);
            using var reader = new BinaryReader(pipe, Encoding.UTF8, leaveOpen: true);

            writer.Write(Layout);
            writer.Write(handOver.Language);
            writer.Write(handOver.Log.File is not null);
            writer.Write(handOver.Log.File ?? "");
            writer.Write(handOver.Log.Keeps);
            writer.Write(handOver.Log.Kept.Count);
            foreach (var line in handOver.Log.Kept) writer.Write(line);
            writer.Flush();

            while (true)
            {
                switch (reader.ReadByte())
                {
                    case RunProgram:
                        var started = (run ?? Installer.Start)(new ProgramToRun(reader.ReadString(), "", reader.ReadBoolean()));
                        writer.Write(started.Started);
                        writer.Write(started.ExitCode is not null);
                        writer.Write(started.ExitCode ?? 0);
                        break;

                    case ExecProgram:
                        var file = reader.ReadString();
                        var parameters = reader.ReadString();
                        var folder = reader.ReadString();
                        var show = reader.ReadInt32();
                        var wait = reader.ReadBoolean();
                        writer.Write((exec ?? SetupCodeHost.Start)(file, parameters, folder, show, wait, out var code));
                        writer.Write(code);
                        break;

                    default:
                        // Nothing this setup knows how to answer, so nothing more is said.
                        return;
                }

                writer.Flush();
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException)
        {
            // The pipe is closed: the second setup has ended.  EndOfStreamException is an IOException.
        }
    }
}

/// <summary>
/// The second setup's side (<see cref="ElevatedSetup"/>): what the setup that started it handed over, and the
/// programs it has that setup start.  Safe from any thread.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class OriginalSetup : IDisposable
{
    private readonly object gate = new();
    private readonly Stream pipe;
    private readonly BinaryWriter writer;
    private readonly BinaryReader reader;

    /// <param name="pipe">The pipe, with the first setup at its other end.  It becomes this object's.</param>
    /// <exception cref="IOException">The pipe is closed.</exception>
    /// <exception cref="InvalidDataException">What came over it is not what the first setup tells.</exception>
    public OriginalSetup(Stream pipe)
    {
        this.pipe = pipe;
        writer = new BinaryWriter(pipe, Encoding.UTF8, leaveOpen: true);
        reader = new BinaryReader(pipe, Encoding.UTF8, leaveOpen: true);

        if (reader.ReadInt32() != ElevatedSetup.Layout) throw new InvalidDataException();

        var language = reader.ReadString();
        var hasFile = reader.ReadBoolean();
        var file = reader.ReadString();
        var keeps = reader.ReadBoolean();
        var count = reader.ReadInt32();
        if (count < 0) throw new InvalidDataException();

        var kept = new List<string>();
        for (var i = 0; i < count; i++) kept.Add(reader.ReadString());
        HandOver = new SetupHandOver(language, new LogHandOver(hasFile ? file : null, kept, keeps));
    }

    public SetupHandOver HandOver { get; }

    /// <summary>Has the first setup start a <c>[Run]</c> program, as the person who started it
    /// (<see cref="InstallRequest.Start"/>).  A program it can't be asked for is not started.</summary>
    public ProgramStart Start(ProgramToRun program)
    {
        lock (gate)
        {
            try
            {
                writer.Write(ElevatedSetup.RunProgram);
                writer.Write(program.Filename);
                writer.Write(program.NoWait);
                writer.Flush();

                var started = reader.ReadBoolean();
                var ended = reader.ReadBoolean();
                var code = reader.ReadInt32();
                return new ProgramStart(started, ended ? code : null);
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                return new ProgramStart(false);
            }
        }
    }

    /// <summary>Has the first setup start a program for the script's code, as the person who started it
    /// (<c>ExecAsOriginalUser</c>).</summary>
    public bool Exec(string file, string parameters, string folder, int show, bool wait, out int code)
    {
        code = 0;
        lock (gate)
        {
            try
            {
                writer.Write(ElevatedSetup.ExecProgram);
                writer.Write(file);
                writer.Write(parameters);
                writer.Write(folder);
                writer.Write(show);
                writer.Write(wait);
                writer.Flush();

                var started = reader.ReadBoolean();
                code = reader.ReadInt32();
                return started;
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                return false;
            }
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            try
            {
                pipe.Dispose();
            }
            catch (IOException)
            {
                // It was closed from the other end.
            }
        }
    }
}
