"""Extract the three active models from hash-verified upstream PyPI wheels."""
import hashlib
import json
from pathlib import Path
import zipfile

root = Path(__file__).resolve().parent.parent
specs = [
    ('.cache/model-provenance/rapidocr_onnxruntime-1.2.3-py3-none-any.whl',
     'c707d3a6eb72d13119afe9602d3cc36d8b2a4a4d74e9575cf1b0e67ed6a27819',
     'ch_PP-OCRv3_det_infer.onnx', '3439588c030faea393a54515f51e983d8e155b19a2e8aba7891934c1cf0de526'),
    ('.cache/wheels-win7/rapidocr_onnxruntime-1.4.4-py3-none-any.whl',
     '971d7d5f223a7a808662229df1ef69893809d8457d834e6373d3854bc1782cbf',
     'ch_PP-OCRv4_rec_infer.onnx', '48fc40f24f6d2a207a2b1091d3437eb3cc3eb6b676dc3ef9c37384005483683b'),
    ('.cache/wheels-win7/rapidocr_onnxruntime-1.4.4-py3-none-any.whl',
     '971d7d5f223a7a808662229df1ef69893809d8457d834e6373d3854bc1782cbf',
     'ch_ppocr_mobile_v2.0_cls_infer.onnx', 'e47acedf663230f8863ff1ab0e64dd2d82b838fceb5957146dab185a89d6215c'),
]
models = root / 'models'
models.mkdir(exist_ok=True)
records = []
for relative, wheel_hash, name, model_hash in specs:
    wheel = root / relative
    if hashlib.sha256(wheel.read_bytes()).hexdigest() != wheel_hash:
        raise ValueError('Upstream wheel SHA-256 mismatch: ' + wheel.name)
    with zipfile.ZipFile(wheel) as archive:
        data = archive.read('rapidocr_onnxruntime/models/' + name)
    if hashlib.sha256(data).hexdigest() != model_hash:
        raise ValueError('Model SHA-256 mismatch: ' + name)
    (models / name).write_bytes(data)
    records.append({'file': name, 'sha256': model_hash, 'source_wheel': wheel.name, 'wheel_sha256': wheel_hash})
(models / 'model-sources.json').write_text(json.dumps(records, indent=2), encoding='utf-8')
(models / 'recognizer-manifest.json').write_text(json.dumps(records[1], indent=2), encoding='utf-8')
print('Verified and prepared three offline OCR models.')
