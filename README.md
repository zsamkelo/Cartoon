# Cartoon Video Converter (Blazor Server, .NET 6)

A kid‑friendly Blazor Server web app that converts a video into a **real cartoon style** using Python ONNX CartoonGAN.
It extracts frames with FFmpeg, processes each frame with Python, and rebuilds an MP4 while preserving the original audio when possible.

---

## Quick Start (Windows)

```bash
# 1) Clone the repository
git clone <your-repo-url>
cd Cartoon

# 2) Install Python 3.11+ and add to PATH
# 3) Install required Python packages
pip install onnxruntime opencv-python numpy

# 4) Download FFmpeg Windows build (full or essentials)
#    Extract to: E:\Z My things\Manzini\Cartoon\FFmpeg\ffmpeg-8.0-full_build\bin
# 5) Update VideoProcessingService.cs paths if different

# 6) Place your video in a known location
# 7) Run the Blazor app
dotnet run

# 8) Open browser at URL printed (e.g., https://localhost:7177)
# 9) Upload video, choose style, click Convert, wait for completion, then download.
```

---

## Features

* Upload a video via the browser.
* Choose a style: **Pixar 3D, Anime, Comic, Sketch**.
* Real-time progress bar.
* Preview and download final MP4.
* Friendly error messages.

---

## Requirements

* .NET 6 SDK
* Python 3.11+ on PATH
* Python packages: `onnxruntime opencv-python numpy`
* FFmpeg & FFprobe installed

---

## Project Structure

```
Cartoon/
├─ Pages/
│  ├─ Index.razor
│  ├─ VideoPreview.razor
├─ Services/
│  └─ VideoProcessingService.cs
├─ Python/
│  ├─ models/
│  │  └─ face_paint_512_v2_0.onnx
│  └─ cartoonGAN_onnx.py
├─ wwwroot/temp/
├─ Program.cs
└─ Cartoon.csproj
```

---

## How it Works

1. Save uploaded video to `wwwroot/temp/<jobId>/input.ext`
2. FFmpeg extracts frames (`frames_in`) and audio (`audio.aac`)
3. Each frame is processed via Python ONNX script:

```bash
python Python/cartoonGAN_onnx.py --input <frame> --output <outFrame> --style "<Style>"
```

4. Rebuild MP4 using FFmpeg with processed frames and audio
5. Serve output at `/temp/<jobId>/output.mp4`

---

## Styles & Multi-Model Support

* Default ONNX model: `face_paint_512_v2_0.onnx` (Pixar/Anime style placeholder)
* Add multiple ONNX models for distinct styles if desired
* Example selection in service:

```csharp
string modelFile = style switch
{
    "Anime" => "face_paint_512_v2_0_anime.onnx",
    "Pixar 3D" => "face_paint_512_v2_0_pixar.onnx",
    "Comic" => "face_paint_512_v2_0_comic.onnx",
    "Sketch" => "face_paint_512_v2_0_sketch.onnx",
    _ => "face_paint_512_v2_0.onnx"
};
```

---

## Troubleshooting

* Python not found: Ensure `python` is on PATH
* `ModuleNotFoundError: No module named 'onnxruntime'`: `pip install onnxruntime`
* FFmpeg H.264 errors (width/height not divisible by 2): handled automatically
* No frames extracted: check video format
* Performance: Sequential processing; parallelization possible

---

## Security & Cleanup

* Temporary frames deleted automatically; input/output remain
* Consider rate limits and authentication for multi-user deployment
