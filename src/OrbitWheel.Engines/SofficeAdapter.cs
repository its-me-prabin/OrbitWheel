using OrbitWheel.Core;
using OrbitWheel.Infrastructure;

namespace OrbitWheel.Engines;

/// <summary>
/// LibreOffice headless adapter. Jobs use Orbit Wheel's own LibreOffice profiles, never the user's.
/// A profile is held by one job at a time (LibreOffice locks it) and reused afterwards: building a
/// fresh profile costs about 15 seconds per conversion, reusing one costs nothing.
/// </summary>
public sealed class SofficeAdapter(Func<string, string> resolveEngine) : IEngineAdapter
{
    public string EngineId => BuiltInActions.Soffice;

    public async Task RunAsync(EngineJob job, IProgress<double> progress, CancellationToken ct)
    {
        var exe = resolveEngine(EngineId);
        var work = Path.Combine(AppPaths.WorkDirectory, $"lo-{job.JobId:N}");
        var outDir = Path.Combine(work, "out");
        Directory.CreateDirectory(outDir);
        var profile = Profiles.Acquire();

        try
        {
            var args = BuildArguments(job.Action, job.Inputs[0], outDir, profile);
            await EngineProcess.RunCheckedAsync(new ProcessSpec(exe, args) { WorkingDirectory = work }, job, ct).ConfigureAwait(false);

            var produced = Directory.EnumerateFiles(outDir).FirstOrDefault()
                ?? throw new OrbException(OrbErrorCode.EngineFailed, "LibreOffice finished without writing a file.");
            File.Move(produced, job.TempOutputFile!, overwrite: true);
        }
        finally
        {
            Profiles.Release(profile);
            TryDelete(work);
        }
    }

    private static readonly ProfilePool Profiles = new(Path.Combine(AppPaths.LocalDirectory, "libreoffice-profiles"));

    /// <summary>Hands out profile folders so no two running jobs share one.</summary>
    internal sealed class ProfilePool(string root)
    {
        private readonly HashSet<int> _inUse = [];

        public string Acquire()
        {
            lock (_inUse)
            {
                var slot = 0;
                while (_inUse.Contains(slot)) slot++;
                _inUse.Add(slot);
                return Directory.CreateDirectory(Path.Combine(root, slot.ToString(System.Globalization.CultureInfo.InvariantCulture))).FullName;
            }
        }

        public void Release(string profile)
        {
            lock (_inUse) _inUse.Remove(int.Parse(Path.GetFileName(profile), System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    public static IReadOnlyList<string> BuildArguments(ActionDescriptor action, string input, string outDir, string profileDir)
    {
        var filter = action.OutputExtension switch
        {
            ".pdf" => "pdf",
            ".docx" => "docx:MS Word 2007 XML",
            ".odt" => "odt",
            ".html" => "html",
            ".txt" => "txt:Text (encoded):UTF8",
            ".csv" => "csv:Text - txt - csv (StarCalc):44,34,76,1,,0,false,true,true",
            ".xlsx" => "xlsx:Calc MS Excel 2007 XML",
            ".ods" => "ods",
            ".pptx" => "pptx:Impress MS PowerPoint 2007 XML",
            ".odp" => "odp",
            _ => throw new OrbException(OrbErrorCode.UnsupportedPair, action.Id),
        };

        var args = new List<string>
        {
            "--headless", "--norestore", "--nologo", "--nodefault", "--nolockcheck", "--nofirststartwizard",
            $"-env:UserInstallation={new Uri(profileDir + Path.DirectorySeparatorChar).AbsoluteUri}",
        };

        // LibreOffice opens PDFs in Draw by default; Writer's PDF import is needed to save a text document.
        if (Path.GetExtension(input).Equals(".pdf", StringComparison.OrdinalIgnoreCase))
        {
            args.Add("--infilter=writer_pdf_import");
        }

        args.AddRange(["--convert-to", filter, "--outdir", outDir, input]);
        return args;
    }

    private static void TryDelete(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
