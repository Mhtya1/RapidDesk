"""Create a fresh, curated portable folder; never deletes source or user files."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import zipfile

root = Path(__file__).resolve().parent.parent
parser = argparse.ArgumentParser()
parser.add_argument('--output', required=True)
parser.add_argument('--resume-incomplete', action='store_true')
args = parser.parse_args()
target = Path(args.output).resolve()
if target.exists() and not args.resume_incomplete:
    raise SystemExit('Output must be a new directory: ' + str(target))
target.mkdir(parents=True, exist_ok=args.resume_incomplete)
omitted = []

def keep(relative):
    parts = relative.parts
    name = relative.name.lower()
    if name.startswith(('license', 'copying', 'notice')):
        return True
    if any(p in ('__pycache__', 'tests', 'test', 'benchmarks', 'examples') for p in parts):
        return False
    if relative.suffix.lower() in ('.pyc', '.pyo', '.pdb', '.lib', '.h', '.c', '.cpp', '.pyi', '.onnx'):
        return False
    if name.startswith('opencv_videoio_ffmpeg') or name.startswith('haarcascade_'):
        return False
    if name.startswith(('_imagingft.', '_imagingtk.', '_imagingcms.', '_webp.')) and name.endswith('.pyd'):
        return False
    if 'numpy' in parts and any(p in ('distutils', 'f2py', 'doc', 'include', 'testing') for p in parts):
        return False
    if 'onnxruntime' in parts and any(p in ('tools', 'datasets', 'quantization', 'transformers', 'backend', 'experimental') for p in parts):
        return False
    if len(parts) == 1 and name in ('pythonw.exe', 'python.cat', '_msi.pyd', 'winsound.pyd', '_sqlite3.pyd', 'sqlite3.dll', '_ssl.pyd', 'libssl-1_1.dll', '_hashlib.pyd', 'libcrypto-1_1.dll'):
        return False
    return True

runtime = root / 'runtime'
for source in runtime.rglob('*'):
    if not source.is_file():
        continue
    relative = source.relative_to(runtime)
    # Replace the OpenCV wheel as a unit, including its metadata.
    replaced = 'cv2' in relative.parts or any(p.startswith('opencv_python-') for p in relative.parts)
    if replaced or not keep(relative):
        omitted.append({'path': 'runtime/' + relative.as_posix(), 'bytes': source.stat().st_size})
        continue
    destination = target / 'runtime' / relative
    destination.parent.mkdir(parents=True, exist_ok=True)
    shutil.copy2(source, destination)

wheel = next((root / '.cache/wheels-minimal').glob('opencv_python_headless-4.5.5.64-*-win_amd64.whl'))
with zipfile.ZipFile(wheel) as archive:
    for member in archive.infolist():
        relative = Path(member.filename)
        if relative.is_absolute() or relative.drive or '..' in relative.parts:
            raise ValueError('Unsafe archive path: ' + member.filename)
        if member.is_dir() or not keep(relative):
            continue
        destination = target / 'runtime/Lib/site-packages' / relative
        if target not in destination.parents:
            raise ValueError('Unsafe archive path: %s -> %s (root %s)' % (member.filename, destination, target))
        destination.parent.mkdir(parents=True, exist_ok=True)
        destination.write_bytes(archive.read(member))

# ORT 1.10's upstream guard only checked C:\Windows\System32 even though
# Windows can load these dependencies from the executable's own directory.
loader = target / 'runtime/Lib/site-packages/onnxruntime/capi/_pybind_state.py'
text = loader.read_text(encoding='utf-8')
old = 'if not os.path.isfile("C:\\\\Windows\\\\System32\\\\vcruntime140_1.dll"):'
new = '''# RapidDesk: accept the shipped app-local Microsoft runtime too.
        import sys
        runtime_dirs = [os.path.dirname(sys.executable), os.path.join(os.environ.get("SystemRoot", "C:\\\\Windows"), "System32")]
        if not any(os.path.isfile(os.path.join(directory, "vcruntime140_1.dll")) for directory in runtime_dirs):'''
if old not in text:
    raise RuntimeError('Upstream ORT runtime guard changed; review patch')
loader.write_text(text.replace(old, new), encoding='utf-8')

for name in ('RapidDesk.exe', 'RapidDesk.exe.config'):
    shutil.copy2(root / '.package-build' / name, target / name)
(target / 'src').mkdir()
shutil.copy2(root / 'src/ocr_worker.py', target / 'src/ocr_worker.py')
(target / 'models').mkdir()
models = ['ch_PP-OCRv3_det_infer.onnx', 'ch_ppocr_mobile_v2.0_cls_infer.onnx', 'ch_PP-OCRv4_rec_infer.onnx']
for name in models:
    shutil.copy2(root / 'models' / name, target / 'models' / name)
shutil.copy2(root / 'models/recognizer-manifest.json', target / 'models/recognizer-manifest.json')
shutil.copy2(root / 'models/model-sources.json', target / 'models/model-sources.json')
shutil.copytree(root / 'licenses', target / 'licenses')
shutil.copy2(root / 'THIRD_PARTY_NOTICES.md', target / 'THIRD_PARTY_NOTICES.md')
with (target / 'THIRD_PARTY_NOTICES.md').open('a', encoding='utf-8') as stream:
    stream.write('\n## 精简便携包说明\n\n本包 OpenCV 改用同版本 opencv-python-headless 4.5.5.64，保留其 LICENSE、第三方许可和 wheel 元数据。移除了 FFmpeg 视频插件、Haar 示例数据、重复模型及开发/测试资源。仅分发实际使用的三个模型；原始 v3 识别模型仍保留在开发项目中，不包含于本包。\n\nONNX Runtime 的 capi/_pybind_state.py 做了一处修改：允许检查程序随附的 vcruntime140_1.dll，而不只检查系统目录。其余推理实现和微软 DLL 未修改。原始来源清单保留，实际分发文件校验值见 package-manifest.json。\n')
(target / '使用说明.txt').write_text('''RapidDesk 精简便携版（Windows x64）

解压整个文件夹，双击 RapidDesk.exe。不要只复制 EXE，不要在压缩包内直接运行。
启动后仅驻留右下角托盘；双击托盘图标打开设置，右键可退出或查看运行状态。
“设置 → 其他 → 开机自动启动”默认勾选，首次运行后加入当前用户登录启动项。
取消勾选并保存即可关闭；无需管理员权限。移动程序目录后，请手动运行一次更新启动路径。
无需另装或配置 Python；内部运行组件、OCR 模型和必要的微软 VC/UCRT DLL 已随附。

默认快捷键（均可修改）：
Ctrl+Alt+A：截图识别，结果自动复制。
Ctrl+Alt+S：仅截图，图片自动复制。
Ctrl+Alt+C：外语译简体中文。
Ctrl+Alt+E：简体中文译外语，默认英语。
已有的自定义快捷键配置会自动沿用。

翻译可先选中其他应用里的文字直接按快捷键；无新选区时使用剪贴板。
按下翻译快捷键立即显示浮窗，不等待松键、取词或网络。有缓存时先显示缓存，松开快捷键后读取选区。
取词时显示“正在读取选中文字”，真正发送翻译请求后才显示服务“正在思考”。
剪贴板读写在后台执行，读取超时会结束等待；翻译请求有总超时，完成后替换为译文并自动复制。
再次按翻译键关闭；等待时关闭会取消请求。窗口可拖动、缩放。
点击窗口右上角的红色图钉后，该窗口独立保留；快捷键打开新的译文窗口。
可以固定多个窗口，固定窗口不响应快捷键、Esc 或 Alt+F4 关闭，点击各自右上角 × 关闭。
读取选区期间固定按钮暂不可用；开始等待翻译或显示译文后即可固定。
相同内容的进行中请求共用一次 API 调用；旧窗口稍后返回结果不会覆盖最新操作的剪贴板。
浮窗使用系统置顶；被遮挡时自动恢复。若已被遮挡、最小化或移出屏幕，再按快捷键会先恢复显示，不重复翻译。
按键时浮窗主动显示到前台并立即把输入焦点交还原窗口，以便后续复制选区；浮窗继续置顶。
返回译文及定时置顶不会反复抢焦点。不覆盖 Windows 权限确认等安全桌面。
相同原文和配置复用本次运行的成功译文缓存（最近128条，退出清空）。
关闭浮窗后重新打开，会立即显示匹配的缓存译文；重新取词因焦点变化中断时保留该译文。
新选中的文字不同才切换到对应翻译；浮窗首次显示在鼠标旁，返回译文和恢复置顶时不重新定位。
不发系统通知、不播放提示音。运行状态和快捷键状态从托盘手动查看。
本发行包不包含界面回归测试入口，正常启动不会运行闪窗测试。

翻译需要在设置填写 OpenAI / DeepSeek 或兼容接口；中文端固定简体中文，外语可选。
本包不包含任何 API Key、个人截图、原文或译文。OCR 全程本地处理。
配置存于 %LOCALAPPDATA%\\RapidDeskTrial，Key 以当前 Windows 用户加密；换电脑需重填。
同目录 runtime-stages.log 仅保留最近80条运行阶段，不记录原文、译文、API Key 或接口地址。

兼容基线：Windows 7 SP1 / 8.1 / 10 / 11，64 位。
需 .NET Framework 4.x（建议4.8）；Win7未必自带。Win7还需常见系统更新及DLL加载补丁。
在线翻译依赖系统TLS 1.2和根证书。已随附运行库不能替代这些系统组件。
本机Windows 11通过无界面识别检查；Win7/8.1/10尚未实机验证，不承诺所有精简系统可用。

保留 licenses、THIRD_PARTY_NOTICES.md 及运行环境内的许可和来源元数据。
''', encoding='utf-8-sig')

manifest = {
    'format': 'portable x64, external runtime, no installer',
    'opencv_wheel': {'file': wheel.name, 'sha256': hashlib.sha256(wheel.read_bytes()).hexdigest()},
    'models': models,
    'modifications': ['ORT guard accepts app-local VC2019 runtime'],
    'files': []
}
for file in sorted(target.rglob('*')):
    if file.is_file():
        manifest['files'].append({'path': file.relative_to(target).as_posix(), 'bytes': file.stat().st_size, 'sha256': hashlib.sha256(file.read_bytes()).hexdigest()})
(target / 'package-manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding='utf-8')
report = {'folder': str(target), 'bytes': sum(f.stat().st_size for f in target.rglob('*') if f.is_file()), 'omitted_original_files': omitted}
(root / 'tests/output').mkdir(parents=True, exist_ok=True)
(root / 'tests/output/package-pruning.json').write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps({'folder': str(target), 'MiB': round(report['bytes']/1048576, 2), 'files': len(manifest['files'])+1}))
