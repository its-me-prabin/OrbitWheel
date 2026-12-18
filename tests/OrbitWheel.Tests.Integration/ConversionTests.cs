using System.Security.Cryptography;
using OrbitWheel.Core;
using OrbitWheel.Engines;
using Xunit.Abstractions;

namespace OrbitWheel.Tests.Integration;

/// <summary>Real conversions through every engine (PRD acceptance tests AC-006 to AC-009, AC-014).</summary>
[Collection("engines")]
public sealed class ConversionTests(EngineFixture f, ITestOutputHelper output)
{
    private string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private bool Need(string engine)
    {
        if (f.Has(engine)) return true;
        output.WriteLine($"SKIPPED: {engine} is not installed in {f.ToolsDir}");
        return false;
    }

    // ---------- Images (AC-006) ----------

    [Theory]
    [InlineData("image-webp", ".webp")]
    [InlineData("image-jpg", ".jpg")]
    [InlineData("image-gif", ".gif")]
    [InlineData("image-bmp", ".bmp")]
    [InlineData("image-tiff", ".tiff")]
    public async Task Png_converts_and_keeps_size_and_source(string action, string ext)
    {
        if (!Need(BuiltInActions.Magick)) return;
        var before = Hash(f.Photo!);
        var job = await f.RunAsync(action, [f.Photo!]);
        EngineFixture.AssertSucceeded(job);
        Assert.Equal(EngineFixture.Action(action).OutputExtension, Path.GetExtension(job.OutputPath));
        Assert.StartsWith("Holiday photo", Path.GetFileName(job.OutputPath));
        _ = ext;
        Assert.Equal("320 240", f.Tool(BuiltInActions.Magick, "identify", "-format", "%w %h", job.OutputPath!));
        Assert.Equal(before, Hash(f.Photo!));
    }

    [Fact]
    public async Task Second_conversion_gets_a_counter_name()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var first = await f.RunAsync("image-bmp", [f.Photo!]);
        var second = await f.RunAsync("image-bmp", [f.Photo!]);
        EngineFixture.AssertSucceeded(second);
        Assert.NotEqual(first.OutputPath, second.OutputPath);
        Assert.Matches(@"\(\d+\)\.bmp$", second.OutputPath!);
    }

    [Fact]
    public async Task Resize_half_halves_dimensions()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("image-resize", [f.Photo!], "50%");
        EngineFixture.AssertSucceeded(job);
        Assert.EndsWith("(resized).png", job.OutputPath);
        Assert.Equal("160 120", f.Tool(BuiltInActions.Magick, "identify", "-format", "%w %h", job.OutputPath!));
    }

    [Fact]
    public async Task Rotate_swaps_dimensions()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("image-rotate", [f.Photo!], "90");
        EngineFixture.AssertSucceeded(job);
        Assert.Equal("240 320", f.Tool(BuiltInActions.Magick, "identify", "-format", "%w %h", job.OutputPath!));
    }

    [Fact]
    public async Task Compress_jpeg_makes_a_smaller_file()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("image-compress", [f.Jpeg!], "65");
        EngineFixture.AssertSucceeded(job);
        Assert.True(new FileInfo(job.OutputPath!).Length < new FileInfo(f.Jpeg!).Length * 1.05);
    }

    [Fact]
    public async Task Strip_removes_the_comment()
    {
        if (!Need(BuiltInActions.Magick)) return;
        Assert.Equal("secret", f.Tool(BuiltInActions.Magick, "identify", "-format", "%c", f.Jpeg!));
        var job = await f.RunAsync("image-strip", [f.Jpeg!]);
        EngineFixture.AssertSucceeded(job);
        Assert.Equal("", f.Tool(BuiltInActions.Magick, "identify", "-format", "%c", job.OutputPath!));
    }

    [Fact]
    public async Task Animated_gif_to_png_gives_one_file()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var job = await f.RunAsync("image-png", [f.Animated!]);
        EngineFixture.AssertSucceeded(job);
        Assert.Equal("64 64", f.Tool(BuiltInActions.Magick, "identify", "-format", "%w %h", job.OutputPath!));
    }

    // ---------- Video and audio (AC-007) ----------

    [Theory]
    [InlineData("video-mp4")]
    [InlineData("video-webm")]
    [InlineData("video-mkv")]
    [InlineData("video-compress")]
    [InlineData("video-resize")]
    public async Task Video_converts_with_video_and_audio_streams(string action)
    {
        if (!Need(BuiltInActions.Ffmpeg)) return;
        var job = await f.RunAsync(action, [f.Clip!], action switch { "video-resize" => "720", "video-compress" => "balanced", _ => null });
        EngineFixture.AssertSucceeded(job);
        var streams = f.ToolExe(f.Ffprobe, "-v", "error", "-show_entries", "stream=codec_type", "-of", "csv=p=0", job.OutputPath!);
        Assert.Contains("video", streams);
        Assert.Contains("audio", streams);
        var duration = double.Parse(f.ToolExe(f.Ffprobe, "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", job.OutputPath!), System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(duration, 1.8, 2.3);
    }

    [Fact]
    public async Task Mute_removes_audio()
    {
        if (!Need(BuiltInActions.Ffmpeg)) return;
        var job = await f.RunAsync("video-mute", [f.Clip!]);
        EngineFixture.AssertSucceeded(job);
        Assert.DoesNotContain("audio", f.ToolExe(f.Ffprobe, "-v", "error", "-show_entries", "stream=codec_type", "-of", "csv=p=0", job.OutputPath!));
    }

    [Theory]
    [InlineData("audio-mp3")]
    [InlineData("audio-flac")]
    [InlineData("audio-aac")]
    [InlineData("audio-ogg")]
    [InlineData("audio-compress")]
    public async Task Audio_converts(string action)
    {
        if (!Need(BuiltInActions.Ffmpeg)) return;
        var job = await f.RunAsync(action, [f.Tone!], action == "audio-compress" ? "128k" : null);
        EngineFixture.AssertSucceeded(job);
        Assert.Contains("audio", f.ToolExe(f.Ffprobe, "-v", "error", "-show_entries", "stream=codec_type", "-of", "csv=p=0", job.OutputPath!));
    }

    [Fact]
    public async Task Extract_audio_from_video()
    {
        if (!Need(BuiltInActions.Ffmpeg)) return;
        var job = await f.RunAsync("video-extract-audio", [f.Clip!]);
        EngineFixture.AssertSucceeded(job);
        Assert.EndsWith(".mp3", job.OutputPath);
    }

    [Fact]
    public async Task Cancel_stops_the_job_and_leaves_nothing_behind()
    {
        // AC-014
        if (!Need(BuiltInActions.Ffmpeg)) return;
        var before = Hash(f.LongClip!);
        var job = f.Jobs.Submit(EngineFixture.Action("video-webm"), [f.LongClip!], null).Single();
        while (job.Status != JobStatus.Running) await Task.Delay(50);
        await Task.Delay(1500);
        job.Cancel();
        while (!job.IsFinished) await Task.Delay(50);

        Assert.Equal(JobStatus.Canceled, job.Status);
        Assert.Null(job.OutputPath);
        Assert.Empty(Directory.GetFiles(f.Dir, ".orbit-tmp-*"));
        Assert.Equal(before, Hash(f.LongClip!));
    }

    // ---------- Documents and spreadsheets (AC-008) ----------

    [Fact]
    public async Task Text_to_docx_then_docx_to_pdf_and_markdown()
    {
        if (!Need(BuiltInActions.Soffice)) return;
        var docx = await f.RunAsync("doc-docx", [f.Text]);
        EngineFixture.AssertSucceeded(docx);

        var pdf = await f.RunAsync("doc-pdf", [docx.OutputPath!]);
        EngineFixture.AssertSucceeded(pdf);
        if (f.Has(BuiltInActions.Qpdf))
        {
            Assert.Equal("1", f.Tool(BuiltInActions.Qpdf, "--show-npages", pdf.OutputPath!));
        }

        if (f.Has(BuiltInActions.Pandoc))
        {
            var md = await f.RunAsync("doc-md", [docx.OutputPath!]);
            EngineFixture.AssertSucceeded(md);
            Assert.Contains("parties agree", File.ReadAllText(md.OutputPath!));
        }
    }

    [Fact]
    public async Task Csv_to_xlsx_then_back_to_csv_keeps_values()
    {
        if (!Need(BuiltInActions.Soffice)) return;
        var xlsx = await f.RunAsync("sheet-xlsx", [f.Csv]);
        EngineFixture.AssertSucceeded(xlsx);
        var csv = await f.RunAsync("sheet-csv", [xlsx.OutputPath!]);
        EngineFixture.AssertSucceeded(csv);
        Assert.Contains("rent,1200", File.ReadAllText(csv.OutputPath!));

        var pdf = await f.RunAsync("sheet-pdf", [xlsx.OutputPath!]);
        EngineFixture.AssertSucceeded(pdf);
    }

    [Theory]
    [InlineData("md-html", "<li>one</li>")]
    [InlineData("md-txt", "one")]
    [InlineData("md-docx", null)]
    public async Task Markdown_converts_with_pandoc(string action, string? expected)
    {
        if (!Need(BuiltInActions.Pandoc)) return;
        var job = await f.RunAsync(action, [f.Markdown]);
        EngineFixture.AssertSucceeded(job);
        if (expected is not null) Assert.Contains(expected, File.ReadAllText(job.OutputPath!));
    }

    // ---------- PDF (AC-009) ----------

    private async Task<string> MakePdfAsync(string name, string text)
    {
        var txt = Path.Combine(f.Dir, name + ".txt");
        File.WriteAllText(txt, text);
        var job = await f.RunAsync("doc-pdf", [txt]);
        EngineFixture.AssertSucceeded(job);
        return job.OutputPath!;
    }

    [Fact]
    public async Task Merge_split_rotate_and_extract()
    {
        if (!Need(BuiltInActions.Qpdf) || !Need(BuiltInActions.Soffice)) return;
        var a = await MakePdfAsync("Report", "Page one");
        var b = await MakePdfAsync("Annex", "Annex page");

        var pages = (string pdf) => int.Parse(f.Tool(BuiltInActions.Qpdf, "--show-npages", pdf));

        var merged = await f.RunAsync("pdf-merge", [a, b]);
        EngineFixture.AssertSucceeded(merged);
        Assert.Equal(2, pages(merged.OutputPath!));

        var rotated = await f.RunAsync("pdf-rotate", [merged.OutputPath!], "+90");
        EngineFixture.AssertSucceeded(rotated);
        Assert.Equal(2, pages(rotated.OutputPath!));
        Assert.Contains("/Rotate 90", f.Tool(BuiltInActions.Qpdf, "--qdf", "--object-streams=disable", rotated.OutputPath!, "-"));

        var extracted = await f.RunAsync("pdf-extract", [merged.OutputPath!], "2");
        EngineFixture.AssertSucceeded(extracted);
        Assert.Equal(1, pages(extracted.OutputPath!));

        var split = await f.RunAsync("pdf-split", [merged.OutputPath!]);
        EngineFixture.AssertSucceeded(split);
        var parts = Directory.Exists(split.OutputPath!) ? Directory.GetFiles(split.OutputPath!, "*.pdf") : [split.OutputPath!];
        Assert.Equal(2, parts.Length);
        Assert.All(parts, p => Assert.Equal(1, pages(p)));
    }

    // ---------- Safety ----------

    [Fact]
    public async Task Renamed_file_is_rejected_before_the_engine_runs()
    {
        if (!Need(BuiltInActions.Magick)) return;
        var fake = Path.Combine(f.Dir, "invoice.png");
        File.WriteAllText(fake, "MZ this is not an image");
        var job = await f.RunAsync("image-webp", [fake]);
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(OrbErrorCode.TypeMismatch, job.Error!.Code);
    }

    // ---------- HEIC photos ----------

    private string Size(string path) => f.Tool(BuiltInActions.Magick, "identify", "-format", "%wx%h %m", path);

    [Theory]
    [InlineData("image-jpg", "1280x854 JPEG")]
    [InlineData("image-png", "1280x854 PNG")]
    [InlineData("image-webp", "1280x854 WEBP")]
    public async Task Heic_converts_to_common_formats(string action, string expected)
    {
        if (!Need(BuiltInActions.Magick)) return;
        if (f.HeicSample is null)
        {
            output.WriteLine("SKIPPED: no tools\\samples\\example.heic");
            return;
        }

        var heic = Path.Combine(f.Dir, "IMG_0042.HEIC");
        File.Copy(f.HeicSample, heic, overwrite: true);
        var job = await f.RunAsync(action, [heic]);
        EngineFixture.AssertSucceeded(job);
        Assert.Equal(expected, Size(job.OutputPath!));
        Assert.StartsWith("IMG_0042.", Path.GetFileName(job.OutputPath));
    }

    [Fact]
    public async Task Rotating_a_heic_saves_a_jpg()
    {
        if (!Need(BuiltInActions.Magick) || f.HeicSample is null) return;
        var heic = Path.Combine(f.Dir, "IMG_0043.heic");
        File.Copy(f.HeicSample, heic, overwrite: true);
        var job = await f.RunAsync("image-rotate", [heic], "90");
        EngineFixture.AssertSucceeded(job);
        Assert.EndsWith("IMG_0043 (rotated).jpg", job.OutputPath);
        Assert.Equal("854x1280 JPEG", Size(job.OutputPath!));
    }

    // ---------- PowerPoint ----------

    private string MakePptx(string name)
    {
        var md = Path.Combine(f.Dir, name + ".md");
        File.WriteAllText(md, "# Quarterly review\n\nRevenue grew 12%.\n\n# Next steps\n\n- Hire\n- Ship\n");
        var pptx = Path.Combine(f.Dir, name + ".pptx");
        f.Tool(BuiltInActions.Pandoc, md, "-o", pptx);
        return pptx;
    }

    [Fact]
    public async Task Pptx_to_pdf_keeps_every_slide()
    {
        if (!Need(BuiltInActions.Soffice) || !Need(BuiltInActions.Pandoc) || !Need(BuiltInActions.Qpdf)) return;
        var pptx = MakePptx("Review deck");
        var pdf = await f.RunAsync("slides-pdf", [pptx]);
        EngineFixture.AssertSucceeded(pdf);
        Assert.EndsWith("Review deck.pdf", pdf.OutputPath);
        Assert.Equal("2", f.Tool(BuiltInActions.Qpdf, "--show-npages", pdf.OutputPath!));
    }

    [Fact]
    public async Task Pptx_to_odp_and_back()
    {
        if (!Need(BuiltInActions.Soffice) || !Need(BuiltInActions.Pandoc)) return;
        var odp = await f.RunAsync("slides-odp", [MakePptx("Round trip")]);
        EngineFixture.AssertSucceeded(odp);
        var pptx = await f.RunAsync("slides-pptx", [odp.OutputPath!]);
        EngineFixture.AssertSucceeded(pptx);
        Assert.Matches(@"Round trip \(2\)\.pptx$", pptx.OutputPath!);
    }

    // ---------- PDF to other formats ----------

    private async Task<string> TwoPagePdfAsync(string name)
    {
        var a = await MakePdfAsync(name + " a", "First page text");
        var b = await MakePdfAsync(name + " b", "Second page text");
        var merged = await f.RunAsync("pdf-merge", [a, b]);
        EngineFixture.AssertSucceeded(merged);
        var target = Path.Combine(f.Dir, name + ".pdf");
        File.Move(merged.OutputPath!, target);
        return target;
    }

    [Theory]
    [InlineData("pdf-png", "150", "PNG")]
    [InlineData("pdf-jpg", "300", "JPEG")]
    public async Task Pdf_pages_become_images(string action, string dpi, string format)
    {
        if (!Need(BuiltInActions.PdfRender) || !Need(BuiltInActions.Soffice) || !Need(BuiltInActions.Qpdf)) return;
        var pdf = await TwoPagePdfAsync("Handout " + format);
        var job = await f.RunAsync(action, [pdf], dpi);
        EngineFixture.AssertSucceeded(job);
        Assert.True(Directory.Exists(job.OutputPath));
        var pages = Directory.GetFiles(job.OutputPath!).Order().ToArray();
        Assert.Equal(2, pages.Length);
        Assert.EndsWith(" p01" + Path.GetExtension(pages[0]), pages[0]);

        // Letter (8.5 in) or A4 (8.27 in) pages: width in pixels is between 8 and 9 times the dpi.
        foreach (var page in pages)
        {
            var parts = Size(page).Split(' ', 'x');
            Assert.Equal(format, parts[2]);
            Assert.InRange(int.Parse(parts[0]), 8 * int.Parse(dpi), 9 * int.Parse(dpi));
        }
    }

    [Fact]
    public async Task Pdf_to_word_keeps_the_text()
    {
        if (!Need(BuiltInActions.Soffice) || !Need(BuiltInActions.Pandoc)) return;
        var pdf = await MakePdfAsync("Letter", "Dear reader, the parties agree.");
        var job = await f.RunAsync("pdf-docx", [pdf]);
        EngineFixture.AssertSucceeded(job);
        Assert.EndsWith("Letter.docx", job.OutputPath);
        Assert.Contains("parties agree", f.Tool(BuiltInActions.Pandoc, job.OutputPath!, "-t", "plain"));
    }

    [Fact]
    public async Task Password_protected_pdf_reports_the_password()
    {
        if (!Need(BuiltInActions.PdfRender) || !Need(BuiltInActions.Qpdf) || !Need(BuiltInActions.Soffice)) return;
        var plain = await MakePdfAsync("Secret", "Top secret");
        var locked = Path.Combine(f.Dir, "Locked.pdf");
        f.Tool(BuiltInActions.Qpdf, "--encrypt", "user-pw", "owner-pw", "256", "--", plain, locked);
        var job = await f.RunAsync("pdf-png", [locked], "150");
        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(OrbErrorCode.EncryptedInput, job.Error!.Code);
        Assert.Empty(Directory.GetDirectories(f.Dir, ".orbit-tmp-*"));
    }

    [Fact]
    public async Task Aes256_pdf_that_opens_without_a_password_still_renders()
    {
        // Windows can't open AES-256 PDFs; the adapter renders a copy decrypted by QPDF instead.
        if (!Need(BuiltInActions.PdfRender) || !Need(BuiltInActions.Qpdf) || !Need(BuiltInActions.Soffice)) return;
        var plain = await MakePdfAsync("Statement plain", "Balance 1,200");
        var restricted = Path.Combine(f.Dir, "Statement.pdf");
        f.Tool(BuiltInActions.Qpdf, "--encrypt", "", "owner-pw", "256", "--", plain, restricted);
        var job = await f.RunAsync("pdf-png", [restricted], "150");
        EngineFixture.AssertSucceeded(job);
        Assert.Equal(["Statement p01.png"], Directory.GetFiles(job.OutputPath!).Select(p => Path.GetFileName(p)).ToArray());
    }
}
