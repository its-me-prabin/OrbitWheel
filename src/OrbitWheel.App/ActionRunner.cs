using System.Windows;
using System.Windows.Threading;
using OrbitWheel.Core;
using OrbitWheel.Engines;
using OrbitWheel.Infrastructure;
using OrbitWheel.Windows;

namespace OrbitWheel.App;

/// <summary>Runs a chosen action from any entry point: wheel, action list, drop window (PRD: Every entry point reaches the same pipeline).</summary>
public sealed class ActionRunner(AppServices services, TrayIcon tray)
{
    public void Run(ActionDescriptor action, IReadOnlyList<string> files, Preset? preset, ScreenPoint? anchor, string entryPoint)
    {
        services.Stats.Increment($"entry.{entryPoint}");
        var where = anchor ?? MonitorHelper.CursorPosition();

        if (!action.IsProcessing)
        {
            ShellActions.Run(action.Id, files);
            return;
        }

        if (action.Editor != ActionEditor.None)
        {
            // Open after the drop has finished, so the app the file came from isn't kept waiting.
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Background, () => OpenEditor(action, files, where));
            return;
        }

        string? presetValue = null;
        if (action.Presets.Length > 0)
        {
            if (preset is null)
            {
                var last = services.Settings.LastPreset.GetValueOrDefault(action.Id);
                preset = action.Presets.FirstOrDefault(p => p.Id == last && !p.NeedsInput)
                         ?? action.Presets.FirstOrDefault(p => !p.NeedsInput)
                         ?? action.Presets[0];
            }

            presetValue = preset.Value;
            if (preset.NeedsInput)
            {
                presetValue = PromptDialog.Ask(action.Label, preset.InputPrompt!);
                if (string.IsNullOrWhiteSpace(presetValue)) return;
            }
            else if (services.Settings.LastPreset.GetValueOrDefault(action.Id) != preset.Id)
            {
                services.Settings.LastPreset[action.Id] = preset.Id;
                services.SaveSettings();
            }
        }

        Submit(action, files, presetValue, where);
    }

    private void OpenEditor(ActionDescriptor action, IReadOnlyList<string> files, ScreenPoint where)
    {
        switch (action.Editor)
        {
            case ActionEditor.Crop:
                CropEditorWindow.Open(files[0], crop => Submit(action, files.Take(1).ToList(), crop.ToString(), where));
                break;
            case ActionEditor.Background:
                // The last settings come back next time; the same look applies to every picture dropped.
                BackgroundSpec start;
                try
                {
                    start = BackgroundSpec.Parse(services.Settings.LastPreset.GetValueOrDefault(action.Id));
                }
                catch (OrbException)
                {
                    start = BackgroundSpec.Default;
                }

                BackgroundEditorWindow.Open(files[0], files.Count, start, spec =>
                {
                    services.Settings.LastPreset[action.Id] = spec.ToString();
                    services.SaveSettings();
                    Submit(action, files, spec.ToString(), where);
                });
                break;
        }
    }

    private void Submit(ActionDescriptor action, IReadOnlyList<string> files, string? presetValue, ScreenPoint where)
    {
        IReadOnlyList<Job> jobs;
        try
        {
            jobs = services.Jobs.Submit(action, files, presetValue);
        }
        catch (OrbException ex)
        {
            ResultCard.ShowMessage(ex.Error.Message, $"{ex.Error.NextStep} ({ex.Error.CodeText})", where);
            return;
        }

        new ResultCard(jobs, where).Show();

        foreach (var job in jobs)
        {
            job.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(Job.IsFinished) || !job.IsFinished) return;
                var longJob = job.Finished - job.Created > TimeSpan.FromSeconds(10);
                Application.Current.Dispatcher.BeginInvoke(() =>
                {
                    if (job.Status == JobStatus.Failed && job.Error is { } err)
                    {
                        tray.Notify($"{job.ActionLabel} failed", $"{job.Title}: {err.Message} ({err.CodeText})", isError: true);
                    }
                    else if (job.Status == JobStatus.Succeeded && longJob)
                    {
                        tray.Notify("Done", $"Saved {Path.GetFileName(job.OutputPath)}", isError: false);
                    }
                });
            };
        }
    }
}
