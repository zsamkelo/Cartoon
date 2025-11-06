#!/usr/bin/env python3
"""
cartoonGAN.py
Enhanced cartoonization with OpenCV and ONNX GAN.
"""

import argparse
import os
import sys
import cv2
import numpy as np

try:
    import onnxruntime as ort
    ONNX_AVAILABLE = True
except ImportError:
    ONNX_AVAILABLE = False
    print("[cartoonGAN] ONNXRuntime not installed. GAN-based cartoonization will not work.")


def cartoonize_opencv(img: np.ndarray, style: str) -> np.ndarray:
    # ... existing OpenCV code unchanged ...
    style = (style or "Pixar 3D").lower()
    # [OpenCV filtering code here, same as before]
    print(f"[cartoonGAN] Applied OpenCV style '{style}'")
    return img  # return final OpenCV cartoon


def cartoonize_gan(img: np.ndarray, model_path: str) -> np.ndarray:
    """Use ONNX model for GAN cartoonization."""
    if not ONNX_AVAILABLE:
        raise RuntimeError("ONNXRuntime not installed. Cannot run GAN inference.")
    if not os.path.exists(model_path):
        raise FileNotFoundError(f"ONNX model not found at {model_path}")

    # Preprocess: resize to 512x512
    input_size = 512
    h, w = img.shape[:2]
    img_resized = cv2.resize(img, (input_size, input_size))
    img_norm = img_resized.astype(np.float32) / 255.0
    img_input = np.transpose(img_norm, (2, 0, 1))[np.newaxis, :]

    session = ort.InferenceSession(model_path)
    input_name = session.get_inputs()[0].name
    output_name = session.get_outputs()[0].name

    output = session.run([output_name], {input_name: img_input})[0]
    out_img = np.clip(np.transpose(output[0], (1, 2, 0)) * 255.0, 0, 255).astype(np.uint8)
    out_img = cv2.resize(out_img, (w, h), interpolation=cv2.INTER_AREA)

    print("[cartoonGAN] Applied GAN-based cartoonization")
    return out_img


def main(argv=None):
    parser = argparse.ArgumentParser(description="Cartoonize an image with style or GAN.")
    parser.add_argument("--input", required=True)
    parser.add_argument("--output", required=True)
    parser.add_argument("--style", default="Pixar 3D")
    parser.add_argument("--gan", action="store_true")
    parser.add_argument("--model", default="models/face_paint_512_v2_0.onnx", help="ONNX model path")
    args = parser.parse_args(argv)

    inp, outp = args.input, args.output
    if not os.path.isfile(inp):
        print(f"[cartoonGAN] Input file not found: {inp}", file=sys.stderr)
        return 2

    os.makedirs(os.path.dirname(outp) or ".", exist_ok=True)
    img = cv2.imread(inp, cv2.IMREAD_COLOR)

    try:
        if args.gan:
            result = cartoonize_gan(img, args.model)
        else:
            result = cartoonize_opencv(img, args.style)
    except Exception as e:
        print(f"[cartoonGAN] Error: {e}", file=sys.stderr)
        return 3

    if not cv2.imwrite(outp, result):
        print(f"[cartoonGAN] Failed to write output: {outp}", file=sys.stderr)
        return 4

    return 0


if __name__ == "__main__":
    sys.exit(main())
