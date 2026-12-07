"""Private stdin/stdout JSON-lines worker. No HTTP listener, no image files."""
import base64
import contextlib
import io
import json
import os
from pathlib import Path
import sys
import time

ROOT = Path(__file__).resolve().parent.parent
MAX_ENCODED = 32 * 1024 * 1024


def create_engine(fast=True, recognizer='v4'):
    with contextlib.redirect_stdout(sys.stderr):
        from rapidocr_onnxruntime import RapidOCR
        return RapidOCR(
            det_model_path=str(ROOT / 'models/ch_PP-OCRv3_det_infer.onnx'),
            cls_model_path=str(ROOT / 'models/ch_ppocr_mobile_v2.0_cls_infer.onnx'),
            rec_model_path=str(ROOT / ('models/ch_PP-OCR%s_rec_infer.onnx' % recognizer)),
            intra_op_num_threads=2, inter_op_num_threads=1,
            det_limit_type='max' if fast else 'min',
            det_limit_side_len=1600 if fast else 736,
        )


def recognize(engine, request):
    encoded = request.get('image', '')
    if not isinstance(encoded, str) or len(encoded) > MAX_ENCODED:
        raise ValueError('Image is too large (maximum 24 MB encoded image).')
    data = base64.b64decode(encoded, validate=True)
    from PIL import Image, ImageOps
    import numpy as np
    with Image.open(io.BytesIO(data)) as source:
        if source.width * source.height > 40000000:
            raise ValueError('Image exceeds 40 million pixels.')
        rgb = ImageOps.exif_transpose(source).convert('RGB')
        # RapidOCR ndarray input is BGR, unlike PIL RGB.
        bgr = np.array(rgb)[:, :, ::-1].copy()
    start = time.monotonic()
    with contextlib.redirect_stdout(sys.stderr):
        result, _ = engine(bgr, use_cls=True)
    lines = []
    for box, text, score in result or []:
        lines.append({'text': text, 'confidence': float(score),
                      'box': [[float(x), float(y)] for x, y in box]})
    return {'ok': True, 'text': '\n'.join(x['text'] for x in lines),
            'lines': lines, 'seconds': round(time.monotonic() - start, 3)}


def main():
    sys.stdin.reconfigure(encoding='utf-8')
    sys.stdout.reconfigure(encoding='utf-8', line_buffering=True)
    engine = None
    while True:
        line = sys.stdin.readline(MAX_ENCODED + 4096)
        if not line:
            break
        try:
            if not line.endswith('\n'):
                raise ValueError('Request too large or incomplete.')
            request = json.loads(line)
            if engine is None:
                engine = create_engine()
            response = {'ok': True} if request.get('warmup') else recognize(engine, request)
        except Exception as exc:
            response = {'ok': False, 'error': '%s: %s' % (type(exc).__name__, exc)}
        sys.stdout.write(json.dumps(response, ensure_ascii=True) + '\n')
        if not line.endswith('\n'):
            break


if __name__ == '__main__':
    main()
