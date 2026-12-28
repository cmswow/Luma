# Luma 0.7.0 구성 요소

Luma는 비상업적 연구 및 평가를 위한 Windows 프로토타입입니다. 다음 구성 요소는 각 권리자의 조건을 따릅니다.

- [SegFormer B0 · ADE20K, NVIDIA 원본](https://huggingface.co/nvidia/segformer-b0-finetuned-ade-512-512) 및 [Xenova의 ONNX 변환본](https://huggingface.co/Xenova/segformer-b0-finetuned-ade-512-512). Models/segments.onnx는 원래 model_quantized.onnx의 파일명만 변경했습니다. NVIDIA Source Code License for SegFormer 전문은 SegFormer-LICENSE.txt에 있습니다. [제3.3조](https://github.com/NVlabs/SegFormer/blob/master/LICENSE)에 따라 비상업적 연구 또는 평가에만 사용하세요.
- [Depth Anything V2 Small 원본](https://huggingface.co/depth-anything/Depth-Anything-V2-Small) 및 [onnx-community의 변환본](https://huggingface.co/onnx-community/depth-anything-v2-small). Models/depth.onnx는 원래 model_quantized.onnx의 파일명만 변경했습니다. Small 모델에는 Apache License 2.0이 적용됩니다. Depth-Anything-Apache-2.0.txt를 참조하세요.
- Microsoft.ML.OnnxRuntime 및 Managed 1.22.1, Microsoft.Web.WebView2 1.0.3650.58, System.Numerics.Tensors 9.0.0. 이 폴더에 각 배포본의 라이선스와 고지를 포함했습니다.
- [Motion for JavaScript 15.0.3](https://www.npmjs.com/package/motion/v/15.0.3). Web/motion.js의 저작권 및 MIT 라이선스는 motion-LICENSE.md를 참조하세요.
- 하늘고래역 C는 GPT로 만든 초기 시안을 참조해 Gemini가 다시 그린 2720 × 1530 원화를 사용합니다. GPT 이미지 도구로 고래 뒤의 하늘과 오른쪽 아래 풀밭을 보완했습니다. 배경의 구름, 파도, 식물과 인물 주변 효과는 로컬 렌더러에서 계산합니다. 고래의 윤곽선, 몸통과 꼬리의 동작, 예제 영역 보정은 별도 코드로 구현했습니다.
- [Microsoft Windows SDK for .NET](https://www.nuget.org/packages/Microsoft.Windows.SDK.NET.Ref/10.0.19041.87) 및 WinRT.Runtime. Windows 미디어 세션 연동과 오디오 재생에 사용합니다. [Microsoft SDK 조건](https://aka.ms/WinSDKLicenseURL)을 참고하세요.
- [Open-Meteo](https://open-meteo.com/) 현재 날씨 데이터는 [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/)을 따릅니다. 앱에서는 기온을 반올림하고 날씨 코드를 한국어와 자체 아이콘으로 표시합니다.
- Audio/Afterglow.wav는 이 배경의 예제용으로 Sound에서 새로 만든 40초 연주곡입니다. NOVA는 가상 표기이며 실제 연주자나 배포 아티스트의 이름으로 사용하지 않았습니다.
