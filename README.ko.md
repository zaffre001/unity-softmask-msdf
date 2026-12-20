# Unity UI용 소프트마스크와 MSDF 글자

Unity UI(uGUI)에 쓰는 작은 패키지 두 개입니다. 하나만 써도 되고 같이 써도 됩니다.

| 패키지 | 하는 일 |
|---|---|
| [`com.zaffre001.softmask`](Packages/com.zaffre001.softmask) | UI를 둥근 사각형, 타원, 구멍, 그림 모양으로 자른다. 가장자리가 매끈하고, 흐리게도 된다 |
| [`com.zaffre001.msdftext`](Packages/com.zaffre001.msdftext) | 크기를 키워도 선명한 글자를 그린다. 테와 그림자도 된다 |

둘 다 설치하면 글자도 마스크에 잘립니다. 따로 설정할 것은 없습니다.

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

- 색, 테, 그림자를 정점에 담습니다. 글꼴이 같으면 꾸밈이 달라도 재질이 하나입니다.
- 굽지 않은 글자는 처음 나올 때 폴백 글꼴에서, 없으면 기기 글꼴에서 만듭니다. 같은 배치로 그려집니다.

### 본문과 제목

글꼴 자산의 인스펙터에서 **Compress**로 고르고 **Bake**를 누릅니다.

| Compress | 담는 것 | 쓰는 곳 |
|---|---|---|
| 켬(기본) | 거리 하나. PC는 BC4, 휴대폰은 ASTC 6x6 | 본문. 아주 크게 키우면 가장자리가 조금 고르지 않다 |
| 끔 | 여러 채널 거리를 압축 없이. ASTC 6x6의 9배 용량 | 150px쯤 넘는 제목. 쓸 글자만 굽는다 |

데모 글꼴의 2,445자를 압축해서 구우면 2816 x 2800 아틀라스에 3.8MB입니다. 18코어 Mac에서 5초쯤 걸립니다.

테와 그림자는 **Distance range**의 절반까지만 나갑니다. 글자 크기의 몇 %인지 인스펙터에 나옵니다.

명령줄에서 구울 수도 있습니다.

```
Unity -batchmode -quit -projectPath . -executeMethod Zaffre.UI.EditorTools.MsdfFontBaker.RunFromCommandLine -font "Assets/Fonts/Title.ttf" -charset Ascii,Hangul2350
```

다른 옵션은 [`MsdfFontBaker.cs`](Packages/com.zaffre001.msdftext/Editor/MsdfFontBaker.cs)에 있습니다.

### 한계

- 리치 텍스트, 커닝, 합자, 오른쪽에서 왼쪽으로 쓰는 글은 되지 않습니다. 필요하면 TextMeshPro를 쓰세요.
- 색이 있는 그림 문자는 나오지 않습니다.
- 가변 글꼴은 기본 모양으로만 굽습니다. CFF2와 비트맵 글꼴은 구울 수 없습니다.

## 확인한 환경

macOS의 Unity 6000.2.10f1에서 Built-in 파이프라인과 URP 17.2로 확인했습니다. macOS 플레이어는 오류 없이 빌드됩니다. HDRP와 XR은 확인하지 않았습니다.

## 개발

이 저장소는 두 패키지를 담은 Unity 프로젝트입니다. Unity로 열어서 고치면 됩니다.

- 테스트: **Window > General > Test Runner**의 Edit Mode
- 데모: `Assets/Demo`의 장면 둘. **Demo > Rebuild Scenes and Pictures**로 장면과 위의 그림을 다시 만듭니다.

## 라이선스

[MIT](LICENSE)입니다. 거리장 생성기는 Viktor Chlumsky의 [msdfgen](https://github.com/chlumsky/msdfgen)(MIT)을 C#으로 옮긴 것입니다([고지](Packages/com.zaffre001.msdftext/Third%20Party%20Notices.md)). 데모 글꼴인 하다 타입 파운드리의 레벨업은 [SIL Open Font License](Assets/Demo/Fonts/LevelUp-LICENSE.txt)를 따르고, 패키지에는 들어 있지 않습니다.
