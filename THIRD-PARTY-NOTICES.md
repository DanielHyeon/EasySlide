# Third-party notices

Axicultus includes material from the third-party projects listed below.

## Fluent UI System Icons

- Project: https://github.com/microsoft/fluentui-system-icons
- Version: commit 41089846ad80c5749df505aef35a68712c1561b9 (main, downloaded 2026-11-17)
- What is used: the SVG path data of the icons listed in `Axicultus/Global/ModernIcons.cs`, copied into that source file and drawn by the app. No image or font file of the project is included.
- Licence: MIT. The licence text below is copied unchanged from the project's `LICENSE` file at that commit.

```text
MIT License

Copyright (c) 2020 Microsoft Corporation

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Sofie ATEM Connection (atem-connection)

- Project: https://github.com/nrkno/sofie-atem-connection
- Version: commit de1156fbf46bf8b6baf0c0f5fc62c0e42b187982 (downloaded 2026-11-29)
- What is used: the UDP socket logic of `src/lib/atemSocketChild.ts` (the hello, the packet flags, acknowledgement coverage across the 15-bit wrap, resends, restarts and the reconnect backoff), followed when writing `Axicultus.Atem/NetworkAtemConnection.cs` in C#. No file of the project is included.
- Licence: MIT. The licence text below is copied unchanged from the project's `LICENSE` file at that commit.

```text
MIT License

Copyright (c) 2023 Norsk rikskringkasting AS

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## ATEM Mini Emulator

- Project: https://github.com/tin921/atem-mini-emulator
- Version: commit ce84c37a3d2fb7dee207dfef09539dd6cb145b53 (downloaded 2026-11-29)
- What is used: ten datagrams a real ATEM Mini sent when a client connected, copied byte for byte from `sweep/golden/atem-mini_sdk10.2.1_proto2.30/wire.jsonl` into the test fixture `Axicultus.Tests/Atem/AtemMiniConnect.cs`. Only the tests use them.
- Licence: MIT. The licence text below is copied unchanged from the project's `LICENSE` file at that commit.

```text
MIT License

Copyright (c) 2025 Tin Lam

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Blackmagic Design ATEM Switchers SDK interface definitions

- Source: `BMDSwitcherAPI.idl` of the ATEM Switchers SDK (the 8.5-8.6.1 interface set), as published in https://github.com/tomblchr/atem-streamlia (`App/Atem/BMDSwitcherAPI.idl`, commit f27b040beae5ae0e8ca1e9df9d4c335707a7851e)
- What is used: the IIDs, the class id, the method order and the signatures of the interfaces the app calls, transcribed by hand into the COM declarations of `Axicultus.Atem/BlackmagicSdk.cs`. The SDK itself is not included: it comes with ATEM Software Control on the PC that uses USB.
- Licence: Blackmagic Design's permission notice, copied unchanged below from the head of that file (it is also kept at the head of `BlackmagicSdk.cs`).

```text
/* -LICENSE-START-
** Copyright (c) 2020 Blackmagic Design
**
** Permission is hereby granted, free of charge, to any person or organization
** obtaining a copy of the software and accompanying documentation covered by
** this license (the "Software") to use, reproduce, display, distribute,
** execute, and transmit the Software, and to prepare derivative works of the
** Software, and to permit third-parties to whom the Software is furnished to
** do so, all subject to the following:
**
** The copyright notices in the Software and this entire statement, including
** the above license grant, this restriction and the following disclaimer,
** must be included in all copies of the Software, in whole or in part, and
** all derivative works of the Software, unless such copies or derivative
** works are solely in the form of machine-executable object code generated by
** a source language processor.
**
** THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
** IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
** FITNESS FOR A PARTICULAR PURPOSE, TITLE AND NON-INFRINGEMENT. IN NO EVENT
** SHALL THE COPYRIGHT HOLDERS OR ANYONE DISTRIBUTING THE SOFTWARE BE LIABLE
** FOR ANY DAMAGES OR OTHER LIABILITY, WHETHER IN CONTRACT, TORT OR OTHERWISE,
** ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
** DEALINGS IN THE SOFTWARE.
** -LICENSE-END-
*/
```

## Singing recognition (caption auto advance, a056)

The apps include these libraries as NuGet packages (binaries, unchanged). Their licence texts are in the linked projects.

- sherpa-onnx 2.0.3 (`org.k2fsa.sherpa.onnx`, `org.k2fsa.sherpa.onnx.runtime.win-x64`): https://github.com/k2-fsa/sherpa-onnx, Apache License 2.0. Its native package includes ONNX Runtime (https://github.com/microsoft/onnxruntime, MIT).
- NAudio 2.4.0 (`NAudio.Wasapi`, `NAudio.Core`): https://github.com/naudio/NAudio, MIT.

These model files are not in the apps' own folders. The Setup exe carries them (unchanged) and copies them into `%LOCALAPPDATA%\Axicultus\Singing`; without them there, the app downloads them on first use of the "auto" switch:

- Silero VAD (`silero_vad.onnx`), by the Silero Team: https://github.com/snakers4/silero-vad, MIT. From the sherpa-onnx releases.
- SenseVoice-Small (`model.int8.onnx`, `tokens.txt`), by FunAudioLLM, Alibaba Group: https://github.com/FunAudioLLM/SenseVoice, under the FunASR Model Open Source License Agreement, version 1.1 (https://github.com/modelscope/FunASR/blob/main/MODEL_LICENSE; read 2026-11-30: use, copying, modification and sharing are allowed with the source and author named and the model's name kept). The files are the ONNX conversion published at https://huggingface.co/csukuangfj/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17.

## Video files on the output monitor: libVLC (a142)

They are separate files beside the program (`LibVLCSharp.dll`, the folder `libvlc\`) and can be replaced by other builds of the same version. The licence texts are beside them: `LibVLCSharp-LICENSE.txt` (in the repository `LibVLCSharp/LICENSE`), and in `libvlc\` the files `COPYING.LIB.txt` (GNU Lesser General Public License 2.1) and `COPYING.txt` (GNU General Public License 2) of VLC. `libvlc\build-info.txt` says which build the files are.

- LibVLCSharp 3.10.2, by VideoLAN, built from its unchanged source in `LibVLCSharp/` (see its `README.md`): https://github.com/videolan/libvlcsharp, GNU Lesser General Public License 2.1 or later.
- libVLC 3.0.24, by VideoLAN and the VLC authors: https://www.videolan.org/vlc/libvlc.html, GNU Lesser General Public License 2.1 or later. The files are our own build, not VideoLAN's binaries: built from the source at https://code.videolan.org/videolan/vlc (tag 3.0.24, commit `6de05adcbaf2e8b85fe86aad4169393098628119`) with the changes in `LibVLC/patches`, as `LibVLC/README.md` in the repository says. They hold the files of VideoLAN's package `VideoLAN.LibVLC.Windows` 3.0.24, less the four plugins whose files declare the GNU General Public License (`libx26410b`, `liblua`, `libdolby_surround_decoder`, `libheadphone_channel_mixer`) and Lua's scripts. The plugins hold other projects' libraries, built from their source by VLC's build (`contrib/src` in VLC's source names each one, its version and where it comes from; ffmpeg is the largest). Some of them have other terms than libVLC, by VLC's own build rules: GMP and Nettle (GNU General Public License 2 or later, or GNU Lesser General Public License 3 or later), GnuTLS, live555 and asdcplib (marked as needing version 3 of the GNU licences). A copy of the libraries' source archives is kept with each build we give out.

## Lyrics in score pictures: PP-OCRv4 and Kiwi (a057)

Included with the apps, in the OCR helper's folder (`ocr\`):

- ONNX Runtime 1.32.0 (`Microsoft.ML.OnnxRuntime`, binaries unchanged): https://github.com/microsoft/onnxruntime, MIT.
- `ocr\Models\korean_PP-OCRv5_rec_mobile.onnx` and `korean_dict.txt`: PaddleOCR's Korean PP-OCRv5 mobile recognition model (https://github.com/PaddlePaddle/PaddleOCR, Apache License 2.0) as converted to ONNX by the RapidOCR project (https://github.com/RapidAI/RapidOCR, Apache License 2.0), taken unchanged from `https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv5/rec/korean_PP-OCRv5_rec_mobile.onnx` (SHA-256 cd6e2ea50f6943ca7271eb8c56a877a5a90720b7047fe9c41a2e541a25773c9b, as RapidOCR's model list gives it) on 2026-12-01; the character list is the one kept in that file's metadata.
- `ocr\Models\ch_PP-OCRv4_det_infer.onnx`: PaddleOCR's PP-OCRv4 detection model as converted to ONNX by the RapidOCR project (https://github.com/RapidAI/RapidOCR, Apache License 2.0), taken unchanged from the `rapidocr-onnxruntime` 1.4.4 package.
- `Axicultus.Ocr/PpOcr.cs` follows the steps of RapidOCR 1.4.4's pipeline (Apache License 2.0); `Axicultus.Ocr/KiwiSpacer.cs` is a C# rewrite of the `Kiwi.space` routine of kiwipiepy 0.25.1 (https://github.com/bab2min/kiwipiepy, Apache License 2.0).

Not in the apps' own folders. The Setup exe carries it (the library and the model's files as they are in the release's archives) and copies it into `%LOCALAPPDATA%\Axicultus\Kiwi\0.25.0`; without it there, the app downloads it the first time it reads a score deck:

- Kiwi 0.25.0, its Windows library and base model (https://github.com/bab2min/Kiwi, Apache License 2.0; the library's archive names its own third-party parts), from the project's GitHub release v0.25.0.

## Score reading: homr (a089)

Not in the apps' own folders and not in this repository. The service-preparation MCP server (`Axicultus.Mcp`, tools `score_read`, `score_compare` and `score_transcribe`) runs homr as a separate program, `python.exe -I -m homr.main --no-title <picture>`, from an engine folder that `tools\HomrEngine\Install-HomrEngine.ps1` makes (default `%LOCALAPPDATA%\Axicultus\Engines\homr-1.0.0`). Since a109 the Setup exe carries that engine folder unchanged (without Python's `__pycache__` folders) and installs it in the same place; homr's licence is in `python\Lib\site-packages\homr-1.0.0.dist-info\licenses`. The server only starts that program and reads the MusicXML file it writes; no homr code is copied into or linked with Axicultus.

- Uses homr (https://github.com/liebharc/homr), licensed under AGPL-3.0. Version 1.0.0, installed unchanged from PyPI (`homr==1.0.0`, SHA-256 99085af8454d4e5dcc942feb6b1dbb937b79a0f133f478d12e81ae226548d54b). homr's source code: https://github.com/liebharc/homr (commit a48efead7d740e536288f41edeeaaa7280d42273 was read on 2026-12-14).
- homr model weights by the homr contributors, https://github.com/liebharc/homr, licensed under CC BY-SA 4.0. The six ONNX files (`segnet_308`, `encoder_pytorch_model_617`, `decoder_pytorch_model_617`, `staff_relations_pdmx2`, `staff_pieces_h1`, `numbers_v1`) come unchanged from the project's `onnx_checkpoints` release; their SHA-256 values are in `tools\HomrEngine\engine-files.txt`.
- The Python packages homr needs (numpy, onnxruntime, opencv-python-headless, pillow, pypdfium2, rapidocr, shapely and the others in `tools\HomrEngine\requirements.txt`) are installed unchanged from PyPI under their own licences.

## Python for the homr engine: python-build-standalone (a089)

The homr engine folder holds a CPython 3.12.16 build from python-build-standalone (https://github.com/astral-sh/python-build-standalone, release 20261026, `cpython-3.12.16+20261026-x86_64-pc-windows-msvc-install_only.tar.gz`, SHA-256 590dfcbe3a34c07301e6332e13e2188b98655cd072b08afa45a7998dc4c22bc5), unpacked unchanged. python-build-standalone's build scripts are under the Mozilla Public License 2.0; CPython is under the Python Software Foundation License Version 2, and the build's own `python\LICENSE.txt` lists the licences of the libraries compiled into it.

## Drawing scores: MuseScore Studio 4.6.5 (a089, in the Setup exe since a109)

Not in the apps' own folders and not in this repository. The score editor (`Axicultus.ScoreEditor`, `MuseScoreEngine`) and the service-preparation MCP server (decks drawn with `scoreEngine` `musescore`) run `MuseScore4.exe` as a separate program from `%LOCALAPPDATA%\Axicultus\Engines\MuseScore-4.6.5` (or Program Files). Since a109 the Setup exe carries that folder, a portable copy of MuseScore Studio 4.6.5 as released, and installs it in the same place.

- MuseScore Studio (https://musescore.org), Copyright (C) 1999-2025 MuseScore Limited and others, licensed under the GNU General Public License version 3. The licence text goes with the engine as `LICENSE.txt` (from `tools\Installer\MuseScore-LICENSE.txt`, the source's own at tag v4.6.5). The corresponding source code is at https://github.com/musescore/MuseScore/tree/v4.6.5. The sound font in `sound\` keeps its own licence file there.

## Score fonts: Pretendard (a109)

The Setup exe carries `Pretendard-ExtraBold.otf` and `Pretendard-Black.otf` unchanged, for the "modern" score look, and installs them for the user where missing.

- Pretendard (https://github.com/orioncactus/pretendard), Copyright (c) 2021 Kil Hyung-jin, with Reserved Font Name 'Pretendard', and the authors of Source, Inter and M PLUS 1 it is made from; licensed under the SIL Open Font License, Version 1.1. The licence text goes with the fonts as `fonts\Pretendard-LICENSE.txt` (from `tools\Installer\Pretendard-LICENSE.txt`, the project's own).
