# 第三方组件与来源

本项目界面和应用代码独立实现，未使用天若 OCR 的程序集或资源。仓库暂不为自有代码添加项目许可证；以下第三方许可不受此影响。

## OCR 与 Python 组件

- [CPython 3.8.10](https://www.python.org/downloads/release/python-3810/)：官方嵌入式发行版；分发包保留 `runtime/LICENSE.txt`。
- [RapidOCR](https://github.com/RapidAI/RapidOCR)：Apache-2.0；使用 `rapidocr-onnxruntime==1.4.4`。
- [ONNX Runtime](https://github.com/microsoft/onnxruntime)：MIT；使用 1.10.0，分发包保留 `runtime/Lib/site-packages/onnxruntime/LICENSE`。
- NumPy、OpenCV、Pillow、Shapely/GEOS、pyclipper、PyYAML、six、tqdm、coloredlogs、humanfriendly、flatbuffers、protobuf 等：保留原 wheel 内的许可、NOTICE 和发行元数据，位于 `runtime/Lib/site-packages` 相应包或 `*.dist-info`。

## 模型

三个实际使用的模型由 `tools/prepare_models.py` 从 PyPI 的 RapidOCR wheel 提取并校验 SHA-256：

- `ch_PP-OCRv3_det_infer.onnx`：来自 `rapidocr_onnxruntime-1.2.3`，检测模型。
- `ch_PP-OCRv4_rec_infer.onnx`：来自 `rapidocr_onnxruntime-1.4.4`，识别模型。
- `ch_ppocr_mobile_v2.0_cls_infer.onnx`：来自 `rapidocr_onnxruntime-1.4.4`，方向分类模型。

模型来自 RapidOCR / [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) 生态，遵守上游 Apache-2.0 许可和相关通知。模型二进制不直接上传本源码仓库；准备后来源、wheel 与模型哈希记录在 `models/model-sources.json`。打包时保留模型来源记录。

## 微软运行组件

- VC2019 x64 必要运行时：来自 `https://aka.ms/vs/16/release/vc_redist.x64.exe`，准备时验证 Microsoft Authenticode 签名；分发包保留 `licenses/VC2019-license.rtf`。
- UCRT：来自开发机 Windows SDK 的 `Redist/ucrt/DLLs/x64`；分发包保留 `licenses/Windows-SDK-license.rtf`。

准备脚本生成 `runtime/dependency-manifest.json` 与 `runtime/native-manifest.json`，记录组件来源和 SHA-256。原生组件来源清单可能包含构建机路径，对外发布源码不包含这些本地生成文件。

## 精简包修改

`tools/package_minimal.py` 使用同版本 `opencv-python-headless==4.5.5.64` 替换 OpenCV；移除 FFmpeg 视频插件、Haar 示例数据、重复模型及开发 / 测试文件，保留原许可和发行元数据。

ONNX Runtime 的 `capi/_pybind_state.py` 修改了一处检查：允许加载同目录随附的 `vcruntime140_1.dll`，而不只检查系统目录。其余推理实现和微软 DLL 未修改。实际分发文件清单与校验值见便携包的 `package-manifest.json`。
