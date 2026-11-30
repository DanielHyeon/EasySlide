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

## Lyrics in score pictures: PP-OCRv4 and Kiwi (a057)

Included with the apps, in the OCR helper's folder (`ocr\`):

- ONNX Runtime 1.32.0 (`Microsoft.ML.OnnxRuntime`, binaries unchanged): https://github.com/microsoft/onnxruntime, MIT.
- `ocr\Models\korean_PP-OCRv5_rec_mobile.onnx` and `korean_dict.txt`: PaddleOCR's Korean PP-OCRv5 mobile recognition model (https://github.com/PaddlePaddle/PaddleOCR, Apache License 2.0) as converted to ONNX by the RapidOCR project (https://github.com/RapidAI/RapidOCR, Apache License 2.0), taken unchanged from `https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv5/rec/korean_PP-OCRv5_rec_mobile.onnx` (SHA-256 cd6e2ea50f6943ca7271eb8c56a877a5a90720b7047fe9c41a2e541a25773c9b, as RapidOCR's model list gives it) on 2026-12-01; the character list is the one kept in that file's metadata.
- `ocr\Models\ch_PP-OCRv4_det_infer.onnx`: PaddleOCR's PP-OCRv4 detection model as converted to ONNX by the RapidOCR project (https://github.com/RapidAI/RapidOCR, Apache License 2.0), taken unchanged from the `rapidocr-onnxruntime` 1.4.4 package.
- `Axicultus.Ocr/PpOcr.cs` follows the steps of RapidOCR 1.4.4's pipeline (Apache License 2.0); `Axicultus.Ocr/KiwiSpacer.cs` is a C# rewrite of the `Kiwi.space` routine of kiwipiepy 0.25.1 (https://github.com/bab2min/kiwipiepy, Apache License 2.0).

Not in the apps' own folders. The Setup exe carries it (the library and the model's files as they are in the release's archives) and copies it into `%LOCALAPPDATA%\Axicultus\Kiwi\0.25.0`; without it there, the app downloads it the first time it reads a score deck:

- Kiwi 0.25.0, its Windows library and base model (https://github.com/bab2min/Kiwi, Apache License 2.0; the library's archive names its own third-party parts), from the project's GitHub release v0.25.0.
