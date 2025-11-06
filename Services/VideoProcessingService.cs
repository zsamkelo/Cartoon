using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Hosting;

namespace Cartoon.Services
{
    public class VideoProcessingService
    {
        private readonly IWebHostEnvironment _env;
        private readonly ILogger<VideoProcessingService> _logger;

        // Absolute paths to FFmpeg and FFprobe
        private readonly string _ffmpegPath = @"E:\Z My things\Manzini\Cartoon\FFmpeg\ffmpeg-8.0-full_build\bin\ffmpeg.exe";
        private readonly string _ffprobePath = @"E:\Z My things\Manzini\Cartoon\FFmpeg\ffmpeg-8.0-full_build\bin\ffprobe.exe";

        public VideoProcessingService(IWebHostEnvironment env, ILogger<VideoProcessingService> logger)
        {
            _env = env;
            _logger = logger;
        }

        public async Task<VideoProcessResult> ProcessAsync(
            IBrowserFile file, string style, bool useGan = false,
            IProgress<int>? progress = null, CancellationToken ct = default)
        {
            var jobId = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            var wwwroot = _env.WebRootPath ?? Path.Combine(AppContext.BaseDirectory, "wwwroot");
            var tempRoot = Path.Combine(wwwroot, "temp");
            Directory.CreateDirectory(tempRoot);
            var jobDir = Path.Combine(tempRoot, jobId);
            var framesInDir = Path.Combine(jobDir, "frames_in");
            var framesOutDir = Path.Combine(jobDir, "frames_out");
            Directory.CreateDirectory(framesInDir);
            Directory.CreateDirectory(framesOutDir);

            // Save uploaded file
            var inputExt = Path.GetExtension(file.Name);
            if (string.IsNullOrWhiteSpace(inputExt)) inputExt = ".mp4";
            var inputPath = Path.Combine(jobDir, "input" + inputExt);
            await using (var fs = new FileStream(inputPath, FileMode.Create, FileAccess.Write))
            await using (var stream = file.OpenReadStream(2L * 1024 * 1024 * 1024))
            {
                await stream.CopyToAsync(fs, ct);
            }

            // Check dependencies
            await EnsureDependencyAsync("python", "--version", "Python not found or not in PATH.");
            await EnsureDependencyAsync(_ffmpegPath, "-version", "FFmpeg not found at absolute path.");
            await EnsureDependencyAsync(_ffprobePath, "-version", "FFprobe not found at absolute path.");

            // Read FPS
            var fps = await ReadFpsAsync(inputPath);
            if (fps <= 0) fps = 30;

            // Extract frames
            var framesPattern = Path.Combine(framesInDir, "frame_%06d.png");
            await RunProcessAsync(_ffmpegPath, $"-y -i \"{inputPath}\" \"{framesPattern}\"", jobDir, ct);

            // Extract audio
            var audioPath = Path.Combine(jobDir, "audio.aac");
            try
            {
                await RunProcessAsync(_ffmpegPath, $"-y -i \"{inputPath}\" -vn -acodec copy \"{audioPath}\"", jobDir, ct);
            }
            catch
            {
                try
                {
                    await RunProcessAsync(_ffmpegPath, $"-y -i \"{inputPath}\" -vn -ac 2 -ar 48000 -b:a 192k -c:a aac \"{audioPath}\"", jobDir, ct);
                }
                catch
                {
                    audioPath = string.Empty;
                }
            }

            // Process frames with Python CartoonGAN
            var pythonScriptPath = Path.Combine(AppContext.BaseDirectory, "Python", "cartoonGAN.py");
            if (!File.Exists(pythonScriptPath)) throw new FileNotFoundException($"Python script not found: {pythonScriptPath}");

            // Ensure ONNX model exists when GAN is requested
            var onnxModelPath = Path.Combine(AppContext.BaseDirectory, "Python", "models", "face_paint_512_v2_0.onnx");
            if (useGan && !File.Exists(onnxModelPath))
                throw new FileNotFoundException($"ONNX model not found: {onnxModelPath}");

            var frames = Directory.GetFiles(framesInDir, "frame_*.png").OrderBy(p => p).ToArray();
            if (frames.Length == 0) throw new InvalidOperationException("No frames extracted from video.");

            _logger.LogInformation("Processing {FrameCount} frames with {Method}...", frames.Length, useGan ? "ONNX GAN" : "OpenCV");
            for (int i = 0; i < frames.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                var inputFrame = frames[i];
                var outputFrame = Path.Combine(framesOutDir, Path.GetFileName(inputFrame));

                // Build Python args; ensure ONNX model path is absolute when using GAN
                var args = useGan
                    ? $"\"{pythonScriptPath}\" --input \"{inputFrame}\" --output \"{outputFrame}\" --gan --model \"{onnxModelPath}\""
                    : $"\"{pythonScriptPath}\" --input \"{inputFrame}\" --output \"{outputFrame}\" --style \"{style}\"";

                await RunProcessAsync("python", args, jobDir, ct);

                progress?.Report((int)Math.Round(((i + 1) / (double)frames.Length) * 100));
            }

            // Rebuild video
            var outputVideoPath = Path.Combine(jobDir, "output.mp4");
            var outFramesPattern = Path.Combine(framesOutDir, "frame_%06d.png");
            var rebuildArgs = !string.IsNullOrEmpty(audioPath) && File.Exists(audioPath)
                ? $"-y -r {fps.ToString(CultureInfo.InvariantCulture)} -i \"{outFramesPattern}\" -i \"{audioPath}\" -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -pix_fmt yuv420p -c:a aac -shortest \"{outputVideoPath}\""
                : $"-y -r {fps.ToString(CultureInfo.InvariantCulture)} -i \"{outFramesPattern}\" -vf \"scale=trunc(iw/2)*2:trunc(ih/2)*2\" -c:v libx264 -pix_fmt yuv420p \"{outputVideoPath}\"";

            await RunProcessAsync(_ffmpegPath, rebuildArgs, jobDir, ct);

            // Cleanup frames
            TryDeleteDirectory(framesInDir);
            TryDeleteDirectory(framesOutDir);

            var publicUrl = $"/temp/{jobId}/output.mp4".Replace("\\", "/");
            return new VideoProcessResult
            {
                JobId = jobId,
                OutputVideoPath = outputVideoPath,
                PublicUrl = publicUrl,
                FramesProcessed = frames.Length,
                FramesPerSecond = fps
            };
        }

        private static void TryDeleteDirectory(string path)
        {
            try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
        }

        private async Task<double> ReadFpsAsync(string inputPath)
        {
            var output = await RunProcessAsync(_ffprobePath, $"-v 0 -of csv=p=0 -select_streams v:0 -show_entries stream=r_frame_rate \"{inputPath}\"", Path.GetDirectoryName(inputPath) ?? AppContext.BaseDirectory, CancellationToken.None, captureOutput: true);
            if (string.IsNullOrWhiteSpace(output)) return 0;
            var line = output.Trim();
            if (line.Contains('/'))
            {
                var parts = line.Split('/');
                if (double.TryParse(parts[0], NumberStyles.Number, CultureInfo.InvariantCulture, out var num) &&
                    double.TryParse(parts[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var den) && den != 0)
                    return num / den;
                return 0;
            }
            return double.TryParse(line, NumberStyles.Number, CultureInfo.InvariantCulture, out var fps) ? fps : 0;
        }

        private async Task EnsureDependencyAsync(string fileName, string args, string errorMessage)
        {
            try { await RunProcessAsync(fileName, args, AppContext.BaseDirectory, CancellationToken.None); }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Dependency check failed: {FileName}", fileName);
                throw new InvalidOperationException(errorMessage);
            }
        }

        private async Task<string> RunProcessAsync(string fileName, string arguments, string workingDirectory, CancellationToken ct, bool captureOutput = false)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = captureOutput,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            var stdout = new StringBuilder();
            var stderr = new StringBuilder();

            if (captureOutput)
                process.OutputDataReceived += (_, e) => { if (e.Data != null) stdout.AppendLine(e.Data); };
            process.ErrorDataReceived += (_, e) => { if (e.Data != null) stderr.AppendLine(e.Data); };

            if (!process.Start()) throw new InvalidOperationException($"Failed to start process: {fileName}");

            if (captureOutput) process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync(ct);

            if (process.ExitCode != 0)
                throw new InvalidOperationException($"Command failed: {fileName} {arguments}\n{stderr}");

            return captureOutput ? stdout.ToString() : string.Empty;
        }
    }

    public class VideoProcessResult
    {
        public string JobId { get; set; } = string.Empty;
        public string OutputVideoPath { get; set; } = string.Empty;
        public string PublicUrl { get; set; } = string.Empty;
        public int FramesProcessed { get; set; }
        public double FramesPerSecond { get; set; }
    }
}
