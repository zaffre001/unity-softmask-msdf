# Unity UI용 소프트마스크와 MSDF 글자

Unity UI(uGUI)에 쓰는 작은 패키지 두 개입니다. 하나만 써도 되고 같이 써도 됩니다.

| 패키지 | 하는 일 |
|---|---|
| [`com.zaffre001.softmask`](Packages/com.zaffre001.softmask) | UI를 둥근 사각형, 타원, 구멍, 그림 모양으로 자른다. 가장자리가 매끈하고, 흐리게도 된다. 리퀴드 글라스 패널도 그린다 |
| [`com.zaffre001.msdftext`](Packages/com.zaffre001.msdftext) | 크기를 키워도 선명한 글자를 그린다. 리치 텍스트, 커닝, 테, 그림자, 움직이는 빛 효과가 된다 |

- **더 깨끗한 글자.** 16~384px에서 글자 가장자리가 기본 설정의 TextMeshPro보다 글꼴 파일의 외곽선에 두 배쯤 가깝습니다. 제목용으로 압축 없이 구우면 2~10배 가깝습니다. UI Text는 원래 크기에서는 더 정확하지만, 키우면 흐려집니다([측정 결과](#ui-text-textmeshpro와-비교)).
- **꾸밈이 달라도 재질 하나.** 색, 테, 그림자, 글로우, 리치 텍스트를 모두 정점에 담아서, 꾸밈이 다른 글자들도 한 번에 그립니다.
- **소프트마스크까지 한 번에.** 두 패키지를 설치하면 글자도 다른 UI처럼 마스크에 잘립니다. 따로 설정할 것은 없습니다.

TextMeshPro는 GPU를 덜 쓰고, 글 속 그림, 링크, 스타일 시트가 됩니다. 이런 것이 필요하면 TextMeshPro를 쓰세요.

[English](README.md)

## 설치

Unity 6(6000.0 이상)이 필요합니다. Package Manager에서 **Install package from git URL**을 고르고 필요한 주소를 넣습니다.

```
https://github.com/zaffre001/unity-softmask-msdf.git?path=/Packages/com.zaffre001.softmask
https://github.com/zaffre001/unity-softmask-msdf.git?path=/Packages/com.zaffre001.msdftext
```

꼭 패키지로 설치하세요. 소프트마스크를 `Assets`에 복사해 넣으면 글자가 찾지 못해서 잘리지 않습니다.

## 소프트마스크

![소프트마스크 여덟 가지: 모서리마다 다른 반지름, 흐린 가장자리, 타원, 구멍, 별 그림, 흐린 별 그림, 두 겹, 기울인 마스크](docs/softmask.png)

판에 **UI > Effects > Soft Mask**를 붙입니다. 그 아래에 있는 것은 나중에 넣은 것까지 모두 그 모양으로 잘립니다.

```csharp
using Zaffre.UI;

var mask = panel.AddComponent<SoftMask>();
mask.Radius = 40f;                                     // SoftMask.Pill이면 알약이나 원
mask.EdgeBlur = 24f;                                   // 경계에서 안쪽으로 서서히 나타난다
mask.CornerRadii = new Vector4(40f, 40f, 0f, 0f);      // 왼위, 오른위, 오른아래, 왼아래
mask.Shape = SoftMask.MaskShape.Ellipse;
mask.Sprite = star;                                    // 모양에 그림을 곱한다. 아틀라스 속 그림도 된다
mask.TextureBlur = 12f;
mask.Invert = true;                                    // 모양 밖만 남긴다
```

- 모양을 수식으로 그려서, 키우거나 돌리거나 기울여도 가장자리가 늘 화면 한 픽셀 폭입니다.
- 같은 마스크 아래의 그래픽은 재질 하나를 같이 써서 배치가 이어집니다. 마스크를 움직이거나 모양을 바꿔도 재질은 그대로입니다.
- 마스크에 렌더 텍스처를 쓰지 않습니다. 그림을 흐릴 때만 작은 것을 하나 만들고, 그림이나 크기가 바뀔 때만 다시 굽습니다.
- 클릭은 남아 있는 곳에서만 받습니다. 원하지 않으면 **Raycast Filter**를 끕니다.
- `Mask`, `RectMask2D`, 겹친 소프트마스크와 함께 쓸 수 있습니다.

### 리퀴드 글라스

![뒤 그림을 휘어 보이게 하는 유리 카드, 렌즈, 흐린 알약, 둥근 유리 단추](docs/liquid-glass.png)

오브젝트에 **UI > Effects > Liquid Glass**를 붙이고 **Background**에 뒤에 있는 RawImage를 넣습니다.

```csharp
glass.Background = rawImage;
glass.Radius = SoftMask.Pill;
glass.Bevel = 44f;                                     // 휘는 가장자리의 폭
glass.Refraction = 80f;                                // 경계에서 그림이 밀리는 양
glass.Blur = 4f;
glass.Dispersion = 0.4f;                               // 휘는 곳에서 색이 갈라지는 정도
```

- 화면을 읽지 않고 그림 하나를 휘게 합니다. 그래서 추가 패스가 없습니다. 움직이는 배경은 카메라로 렌더 텍스처에 그려서 RawImage에 보여 주면 됩니다(데모 장면이 그렇게 합니다). 둘 사이에 있는 다른 UI는 유리에 비치지 않습니다.
- 같은 배경 앞의 유리들은 재질 하나를 같이 씁니다.
- 흐림이 8쯤을 넘으면 밉맵이 있는 그림을 쓰세요.
- 패널 안의 내용까지 같은 모양으로 자르려면 반지름이 같은 Soft Mask를 붙이고 **Mask Self**를 끕니다.

### 직접 만든 UI 셰이더

기본 UI 재질을 쓰는 그래픽은 저절로 잘립니다. 다른 셰이더에는 몇 줄을 넣어야 하고, 넣을 내용은 [`SoftMask.cginc`](Packages/com.zaffre001.softmask/Shaders/SoftMask.cginc) 맨 위에 있습니다.

```hlsl
#include "Packages/com.zaffre001.softmask/Shaders/SoftMask.cginc"
```

### 한계

- 마스크는 두 겹까지 겹치고, 한 번에 63개까지 켤 수 있습니다. 넘으면 콘솔에 경고가 나옵니다.
- TextMeshPro는 잘리지 않습니다. 그 셰이더에 `SoftMask.cginc`가 없기 때문입니다.
- 그래픽을 하나씩 따로 자릅니다. 그래서 반투명한 가장자리에서는 뒤에 있는 그래픽이 비칩니다.

## MSDF 글자

![큰 제목, 작은 글자, 실행 중에 만든 글자, 기본 Text와의 비교, 테, 그림자, 기울인 글자, 줄바꿈 두 가지](docs/msdf-text.png)

1. Project 창에서 글꼴 파일(ttf, otf)을 오른쪽 클릭하고 **Create > MSDF Font**를 고릅니다. Unity 안에서 굽고 다른 도구는 필요 없습니다.
2. 오브젝트에 **UI > Msdf Text**를 붙이고 글꼴 자산을 넣습니다.

```csharp
using Zaffre.UI;

text.Font = font;
text.Text = "승리";
text.FontSize = 96f;
text.OutlineWidth = 6f;
text.OutlineColor = Color.black;
text.SetShadow(Color.red, new Vector2(0f, -8f), 4f);   // 색, 옮기는 양, 흐림
text.LineBreak = MsdfLineBreak.Character;              // 한글, 한자, 가나는 글자 사이에서도 줄을 바꾼다
```

- 색, 테, 그림자, 효과, 리치 텍스트를 정점에 담습니다. 글꼴이 같으면 꾸밈이 달라도 재질이 하나입니다.
- 굽지 않은 글자는 처음 나올 때 폴백 글꼴에서, 없으면 기기 글꼴에서 만듭니다. 같은 배치로 그려집니다.

### 리치 텍스트와 커닝

![굵게, 기울임, 밑줄, 취소선, 색, 크기를 바꾼 글자와, 커닝을 끄고 켠 같은 낱말](docs/rich-text.png)

| 태그 | 하는 일 |
|---|---|
| `<b>` `<i>` `<u>` `<s>` | 굵게, 기울임, 밑줄, 취소선 |
| `<color=#3ddbb4>` `<#3ddbb4>` `<color=red>` | 글자 색 |
| `<alpha=#80>` | 불투명도. 다음 alpha 태그나 `</alpha>`까지 |
| `<size=48>` `<size=+8>` `<size=150%>` | 캔버스 픽셀 크기, 더하거나 뺄 크기, 컴포넌트 크기에 대한 비율 |
| `<br>` | 줄바꿈 |
| `<noparse>` | 태그를 글자 그대로 보여 준다 |

- 그 밖의 꺾쇠는 글자 그대로 나옵니다. 플레이어가 입력한 글에는 `RichText`를 false로 하세요.
- 굵게와 기울임은 구운 글꼴 하나로 만듭니다. 글자를 살찌우거나 기울입니다.
- 커닝은 구울 때 글꼴 파일에서 읽습니다(GPOS, 또는 예전 kern 표). 0.1.0에서 구운 글꼴 자산은 다시 구워야 커닝이 생깁니다.

### 글로우와 채움 효과

[![색이 움직이며 빛나는 오로라와 홀로그램 글자](docs/glow.gif)](docs/glow.png)

```csharp
text.Effect = MsdfEffect.Aurora;                       // 또는 MsdfEffect.Hologram
text.GlowWidth = 40f;                                  // 0이면 글자 안쪽만 채운다
text.GlowStrength = 0.8f;
```

글로우 폭을 0으로 하면 빛이 글자 안쪽에만 남습니다. 테와 그림자도 그대로 쓸 수 있습니다.

[![글로우 없이 움직이는 색으로 안쪽만 채운 같은 글자](docs/fill.gif)](docs/fill.png)

- 효과는 글자 색에 물을 들이는 방식이라 흰 글자에서 가장 잘 보입니다.
- 글로우를 넓게 하려면 **Distance range**를 넓게 구워야 합니다. 그림의 글꼴은 40텍셀로 구웠습니다.
- `Time.timeScale`이 0이면 효과도 멈춥니다. 계속 움직이게 하려면 프레임마다 `MsdfText.EffectTime = Time.unscaledTime`을 넣습니다.

### 본문과 제목

글꼴 자산의 인스펙터에서 **Compress**로 고르고 **Bake**를 누릅니다.

| Compress | 담는 것 | 쓰는 곳 |
|---|---|---|
| 켬(기본) | 거리 하나. PC는 BC4, 휴대폰은 ASTC 6x6 | 본문. 아주 크게 키우면 가장자리가 조금 고르지 않다 |
| 끔 | 여러 채널 거리를 압축 없이. ASTC 6x6의 9배 용량 | 150px쯤 넘는 제목. 쓸 글자만 굽는다 |

데모 글꼴의 2,445자를 압축해서 구우면 2816 x 2800 아틀라스에 3.8MB입니다. 18코어 Mac에서 5초쯤 걸립니다.

테, 그림자, 글로우는 **Distance range**의 절반까지만 나갑니다. 글자 크기의 몇 %인지 인스펙터에 나옵니다.

명령줄에서 구울 수도 있습니다.

```
Unity -batchmode -quit -projectPath . -executeMethod Zaffre.UI.EditorTools.MsdfFontBaker.RunFromCommandLine -font "Assets/Fonts/Title.ttf" -charset Ascii,Hangul2350
```

다른 옵션은 [`MsdfFontBaker.cs`](Packages/com.zaffre001.msdftext/Editor/MsdfFontBaker.cs)에 있습니다.

### 한계

- 합자, 문맥에 따른 커닝, 오른쪽에서 왼쪽으로 쓰는 글은 되지 않습니다. 리치 텍스트에 그림과 링크는 없습니다.
- 색이 있는 그림 문자는 나오지 않습니다.
- 가변 글꼴은 기본 모양으로만 굽습니다. CFF2와 비트맵 글꼴은 구울 수 없습니다.

## UI Text, TextMeshPro와 비교

![340px의 R과 k: 4배로 키운 UI Text는 흐리고, TextMeshPro는 모서리가 둥글고, 압축한 MSDF 글자는 가장자리가 고르지 않고, MSDF 글자는 깨끗하다](docs/comparison.png)

**정확도.** 그려진 가장자리와 글꼴 파일의 외곽선 사이의 평균 거리입니다. 단위는 1/100픽셀입니다(글자 일곱 개, 검은 바탕에 흰 글자).

| 글자 크기(px) | 16 | 24 | 48 | 96 | 192 | 384 |
|---|---|---|---|---|---|---|
| UI Text, 원래 크기 | 3.9 | 3.0 | 3.0 | 3.3 | 3.3 | 3.5 |
| UI Text, 4배로 키움 | 74.9 | 98.8 | 116.9 | 125.2 | 129.7 | 131.0 |
| TextMeshPro, 90px SDFAA(기본) | 10.7 | 10.1 | 15.5 | 27.2 | 52.5 | 105.0 |
| TextMeshPro, 90px SDF32 | 10.7 | 10.0 | 12.5 | 18.7 | 33.2 | 64.4 |
| MSDF 글자, 52px, 압축 | 4.9 | 4.2 | 6.6 | 11.7 | 22.6 | 44.4 |
| MSDF 글자, 52px | 4.9 | 4.0 | 4.8 | 5.3 | 7.0 | 10.8 |

150px쯤을 넘으면 압축한 아틀라스는 오차가 더 작아도 TextMeshPro보다 나빠 보입니다. 가장자리가 고르지 않기 때문입니다. 제목에는 **Compress**를 끄세요.

**아틀라스.** 데모 글꼴의 2,445자가 압축한 MSDF 아틀라스(BC4)에서는 3.8MB입니다. 기본 설정의 TextMeshPro에서는 글자가 덮는 면적만 21.8MB(Alpha8)입니다.

**CPU.** 새 글을 넣고 메시를 만드는 시간입니다. 단위는 마이크로초입니다.

| | UI Text | TextMeshPro | MSDF 글자 |
|---|---|---|---|
| 12자 | 6.8 | 10.6 | 7.9 |
| 102자, 줄바꿈 있음 | 34 | 88 | 45 |
| 같은 글에 테 | 236 | 88 | 82 |

**그리기 호출.** 테 모양이 열 가지인 글자 40개를 그릴 때 UI Text 1번, TextMeshPro 10번(모양마다 재질 프리셋 하나), MSDF 글자 1번입니다.

**GPU.** 1920 x 1080 화면을 28px 글자로 가득 채워 한 번 그리는 시간입니다. 단위는 마이크로초입니다.

| | 꾸밈 없음 | 테 |
|---|---|---|
| UI Text | 12 | 83 |
| TextMeshPro, Mobile 셰이더(기본) | 10 | 14 |
| TextMeshPro, Distance Field 셰이더 | 22 | 22 |
| MSDF 글자 | 25 | 58 |

테의 굵기가 서로 똑같지는 않으니 테 항목은 대략만 비교하세요. 효과는 더 무겁습니다. 안쪽 채움은 오로라 44µs, 홀로그램 55µs이고, 3px 글로우는 오로라 126µs, 홀로그램 137µs입니다. TextMeshPro의 자체 글로우는 35µs입니다. 움직이지 않는 한 가지 색이고, 글자와 한 번에 그리기 때문에 앞 글자 위에도 빛이 덮입니다. 여기서는 글로우를 글 전체 밑에 따로 한 겹 깝니다. 화면을 가득 채운 리퀴드 글라스 패널은 298µs입니다.

속도는 M5 Max의 macOS 플레이어(Mono, 릴리스)에서 쟀습니다. 여섯 번 잰 값의 중앙값입니다. 다른 프로그램이 같이 돌고 있었습니다. 휴대폰에서는 재지 않았습니다. 다시 재려면 TMP Essential Resources를 가져온 뒤 **Demo > Benchmark**를 씁니다.

## 확인한 환경

macOS의 Unity 6000.2.10f1에서 Built-in 파이프라인과 URP 17.2로 확인했습니다. macOS 플레이어는 빌드해서 돌려 봤습니다. 셰이더는 Direct3D 11, Vulkan, OpenGL ES 3, iOS의 Metal용으로도 컴파일되지만, 거기서 돌려 보지는 않았습니다. 커닝은 글꼴 다섯 개의 모든 ASCII 글자 쌍에서 CoreText와 같습니다(문맥에 따른 모양 바꿈은 끈 상태). HDRP와 XR은 확인하지 않았습니다.

## 개발

이 저장소는 두 패키지를 담은 Unity 프로젝트입니다. Unity로 열어서 고치면 됩니다.

- 테스트: **Window > General > Test Runner**의 Edit Mode
- 데모: `Assets/Demo`의 장면들. **Demo > Rebuild Scenes and Pictures**로 장면과 위의 그림을 다시 만듭니다. 움직이는 그림은 명령줄에서 `-effectFrames <폴더>`로 뽑은 장면들로 만듭니다.
- 벤치마크: TMP Essential Resources를 가져온 뒤 **Demo > Benchmark**를 씁니다. 가져온 파일은 git이 무시합니다.

## 라이선스

[MIT](LICENSE)입니다. 거리장 생성기는 Viktor Chlumsky의 [msdfgen](https://github.com/chlumsky/msdfgen)(MIT)을 C#으로 옮긴 것입니다([고지](Packages/com.zaffre001.msdftext/Third%20Party%20Notices.md)). 데모 글꼴은 SIL Open Font License를 따르고, 패키지에는 들어 있지 않습니다. 하다 타입 파운드리의 레벨업([라이선스](Assets/Demo/Fonts/LevelUp-LICENSE.txt))과 The Inter Project Authors의 Inter([라이선스](Assets/Demo/Fonts/Inter-LICENSE.txt))입니다.
