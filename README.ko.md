# Unity UI용 소프트마스크와 MSDF 글자

Unity UI(uGUI)에 쓰는 작은 패키지 두 개입니다. 하나만 써도 되고 같이 써도 됩니다.

| 패키지 | 하는 일 |
|---|---|
| [`com.zaffre001.softmask`](Packages/com.zaffre001.softmask) | UI를 둥근 사각형, 타원, 구멍, 그림 모양으로 자른다. 가장자리가 매끈하고, 흐리게도 된다. 리퀴드 글라스 패널도 그린다 |
| [`com.zaffre001.msdftext`](Packages/com.zaffre001.msdftext) | 크기를 키워도 선명한 글자를 그린다. 라틴, 키릴, 그리스, 아랍, 히브리, 태국 문자와 한글, 한자, 가나를 쓰고, 리치 텍스트, 글 속 그림, 링크, 테, 그림자, 움직이는 빛 효과가 된다 |

- **더 깨끗한 글자 렌더링.** 16~384px에서 글자 가장자리가 기본 설정의 TextMeshPro보다 글꼴 파일의 외곽선에 두 배쯤 가깝습니다. 제목용으로 압축 없이 구우면 2~10배 가깝습니다. UI Text는 원래 크기에서는 더 정확하지만, 키우면 흐려집니다([측정 결과](#ui-text-textmeshpro와-비교)).
- **꾸밈이 달라도 재질 하나.** 색, 테, 그림자, 글로우, 리치 텍스트를 모두 정점에 담아서, 글꼴이 같으면 꾸밈이 다른 글들도 한 번에 그립니다.
- **수식으로 그리는 소프트마스크.** Unity의 Mask는 가장자리가 계단처럼 깨지고, RectMask2D는 사각형으로만 자릅니다. 소프트마스크는 모양을 수식으로 그려서 키우거나 돌려도 가장자리가 화면 한 픽셀 폭이고, 마스크를 움직여도 재질이 그대로라 배치가 이어집니다.
- **소프트마스크까지 한 번에.** 두 패키지를 설치하면 글자도 다른 UI처럼 마스크에 잘립니다. 따로 설정할 것은 없습니다.
- **다국어 대응.** 글을 배치할 때 글꼴의 OpenType 표를 읽습니다. 아랍 글자가 이어지고, 부호가 글꼴이 정한 자리에 앉고, 오른쪽에서 왼쪽으로 쓰는 글이 왼쪽에서 오른쪽으로 쓰는 글, 숫자와 유니코드 양방향 알고리즘대로 섞입니다. 아랍어, 태국어, 라틴, 키릴 문자로 된 견본 열 줄이 macOS CoreText와 글리프 하나하나까지 같고, 위치도 글꼴 단위 1 안에서 같습니다. TextMeshPro도 커닝, 합자, 부호 위치는 폰트 자산에 옮겨 담아 쓰지만, 아랍 글자를 잇지 않고, 방향이 섞인 글의 순서를 맞추지 않습니다([자세히](#다국어-대응)).

TextMeshPro는 GPU를 덜 씁니다. 입력 필드, 자동 크기, 말줄임과 페이지, 그리고 `<sup>`, `<mark>`, `<font>` 같은 태그가 더 있습니다. 이런 것이 필요하면 TextMeshPro를 쓰세요.

두 패키지 모두 아직 휴대폰에서는 돌려 보지 않았습니다. 확인한 것과 확인하지 않은 것은 [확인한 환경](#확인한-환경)에 있습니다.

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

리퀴드 글라스는 뒤에 있는 그림을 가장자리에서 휘어 보이게 하는 유리 패널입니다. 그림을 흐리거나 휘는 곳의 색을 가를 수도 있습니다.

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
text.LineBreak = MsdfLineBreak.Character;              // 한글도 글자 사이에서 줄을 바꾼다
text.Direction = MsdfDirection.Auto;                   // 문단이 아랍 글자나 히브리 글자로 시작하면 오른쪽부터
```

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
| `<sprite=coin>` `<sprite=3>` `<sprite name="coin" tint=1>` | 글자의 스프라이트 시트에 있는 그림 |
| `<link=id>` | 누를 수 있는 부분 |
| `<style=Title>` | 스타일 시트에 있는 스타일의 태그들 |

- 그 밖의 꺾쇠는 글자 그대로 나옵니다. 플레이어가 입력한 글에는 `RichText`를 false로 하세요.
- 굵게와 기울임은 구운 글꼴 하나로 만듭니다. 글자를 살찌우거나 기울입니다.
- 커닝은 글꼴 파일에서 옵니다. GPOS 표는 글을 배치할 때 읽고, 예전 kern 표는 구울 때 읽습니다.

### 다국어 대응

![모음 부호가 붙은 아랍어, 숫자와 괄호가 든 아랍어, 영어 줄 속의 히브리 낱말, 태국어, 키릴 문자와 그리스 문자, 마침표로 줄을 시작하지 않고 넘어가는 일본어, 어절째 넘어가는 한국어](docs/world.png)

- **모양 잡기.** 글꼴 자산이 글꼴 파일의 GSUB, GPOS, GDEF 표를 갖고 있고, 글을 배치할 때 읽습니다. 아랍 글자의 꼴(`isol` `fina` `medi` `init`), 문자에 꼭 필요한 합자(`rlig`, `rclt`, `ccmp`, `locl`, `calt`), 골라 쓰는 합자(`liga`, `clig`, `Ligatures`로 끈다), 커닝(`kern`, `dist`), 부호(`mark`, `mkmk`, `abvm`, `blwm`)를 씁니다. 굽는 도구는 고른 글자로 글꼴이 만드는 글리프도 함께 굽습니다. Noto Sans Arabic을 263자로 구우면, 글꼴이 그 글자들로 만드는 글리프 186개가 더 들어갑니다.
- **오른쪽에서 왼쪽으로.** 아랍 글자나 히브리 글자로 시작하는 문단은 오른쪽부터 씁니다. `Direction`으로 정할 수도 있습니다. 숫자, 괄호, 끼워 넣기와 격리(U+202A~U+202E, U+2066~U+2069)는 유니코드 양방향 알고리즘을 따르고, 괄호는 뒤집힙니다. 정렬은 화면 기준입니다. `MiddleLeft`는 방향과 상관없이 왼쪽입니다.
- **줄바꿈.** 띄어쓰기, 한자와 가나 사이, U+200B에서 바꿉니다. 。나 」 같은 문장 부호로 줄을 시작하지 않고, (로 줄을 끝내지 않습니다. 한국어 어절은 통째로 넘어가고, `LineBreak`가 `Character`면 글자 사이에서도 바꿉니다. 태국어는 낱말 사이에 띄어쓰기가 없는데 여기에는 사전이 없으니, 낱말 사이에 U+200B를 넣으세요. 줄보다 긴 낱말은 글자 사이에서 끊고, 글자와 그 부호 사이에서는 끊지 않습니다.
- **글자 묶음.** 라틴, 키릴, 그리스, 아랍, 히브리, 태국, 가나, 문장 부호, 그리고 한글 묶음 둘이 있습니다. 한자는 너무 많아서 묶음이 없습니다. 쓰는 글자를 더 넣거나 폴백에 맡기세요.
- **폴백.** 폴백 글꼴이나 기기 글꼴에서 온 글자는 레이아웃 표를 읽지 않습니다. 그래서 아랍 글자는 글꼴의 표현형(presentation form)을 써서 이어지지만, 다른 합자는 없고, 부호는 글자 가운데에 맞추기만 합니다. 오른쪽에서 왼쪽으로 쓰는 순서는 똑같이 맞춥니다.

0.3 전에 구운 글꼴 자산도 글자는 그리지만, 모양을 잡지는 않습니다. 다시 구우세요.

### 글 속 그림, 링크, 스타일 시트

![숫자 줄 속의 동전, 보석, 하트, 글자 색을 따르는 별, 링크 두 개, 스타일 시트로 꾸민 피해 숫자, 이것을 모두 쓴 카드](docs/inline.png)

```csharp
text.Sprites = sheet;                                   // MSDF Sprite Sheet: 텍스처 하나의 스프라이트들
text.StyleSheet = styles;                               // 모든 Msdf Text에 쓰려면 MsdfStyleSheet.Default
text.Text = "<style=Damage>120</style>의 피해. 비용 <sprite=coin> 400. <link=burn>화상</link> 참고.";
text.gameObject.AddComponent<MsdfLinks>().Clicked.AddListener(id => Open(id));
```

- 그림은 글자 크기만큼 크고, 대문자가 있는 높이에 앉습니다. 시트의 **Scale**과 **Middle**로 바꿉니다. 그림 제 색을 쓰고, `tint=1`이면 글자 색을 따릅니다.
- 시트를 쓰는 Msdf Text는 시트의 텍스처도 읽는 글꼴 재질의 사본으로 그려서, 그림이 글자와 같은 배치로 그려집니다. 글꼴과 시트 한 쌍마다 사본이 하나입니다. 시트가 없는 Msdf Text는 글꼴의 재질을 그대로 씁니다.
- 레이캐스트 대상인 Msdf Text에 **UI > Msdf Links**를 붙입니다. 누른 자리의 링크 id로 `Clicked`를 부릅니다. 링크가 아닌 곳을 누르면 부모에게 넘겨서, 단추 안의 글자를 눌러도 단추가 눌립니다. `TryGetLink`는 아무 점에서나 그 밑의 링크를 찾습니다.
- 스타일은 여는 태그와 닫는 태그입니다. 닫는 태그를 비우면 여는 태그들을 닫습니다. 스타일이 다른 스타일을 써도 됩니다. Msdf Text가 보이는 동안 `MsdfStyleSheet.Default`나 시트를 바꿨다면 그 Msdf Text들에 `SetAllDirty`를 부르세요.

### 글로우와 채움 효과

오로라는 초록, 파랑, 보라 띠가 천천히 흐르고, 높낮이가 고르지 않은 빛을 냅니다. 홀로그램은 주사선, 바뀌는 색, 밝은 가장자리, 약한 깜빡임으로 투사된 영상처럼 보입니다.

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

### 굽기 설정

글꼴 자산의 인스펙터에서 **Compress**로 고르고 **Bake**를 누릅니다.

| Compress | 담는 것 | 쓰는 곳 |
|---|---|---|
| 켬(기본) | 거리 하나. PC는 BC4, 휴대폰은 ASTC 6x6 | 본문. 아주 크게 키우면 가장자리가 조금 고르지 않다 |
| 끔 | 여러 채널 거리를 압축 없이. ASTC 6x6의 9배 용량 | 150px쯤 넘는 제목. 쓸 글자만 굽는다 |

데모 글꼴의 2,445자를 압축해서 구우면 2816 x 2800 아틀라스가 됩니다. 18코어 Mac에서 5초쯤 걸립니다.

테, 그림자, 글로우는 **Distance range**의 절반까지만 나갑니다. 글자 크기의 몇 %인지 인스펙터에 나옵니다.

명령줄에서 구울 수도 있습니다.

```
Unity -batchmode -quit -projectPath . -executeMethod Zaffre.UI.EditorTools.MsdfFontBaker.RunFromCommandLine -font "Assets/Fonts/Title.ttf" -charset Ascii,Hangul2350
```

다른 옵션은 [`MsdfFontBaker.cs`](Packages/com.zaffre001.msdftext/Editor/MsdfFontBaker.cs)에 있습니다.

### 한계

- 글자 순서를 바꾸거나 글자를 쪼개는 문자(데바나가리, 벵골, 타밀, 크메르, 미얀마 문자 등)는 모양을 잡지 않습니다. 나스탈리크 우르두어에 필요한 필기체 잇기(cursive attachment)도 없습니다.
- 세로쓰기와 색이 있는 그림 문자는 없습니다. 태국어와 라오어는 U+200B 없이는 낱말 사이에서 줄을 바꾸지 않습니다.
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
| 12자 | 6.6 | 10.5 | 7.5 |
| 한국어 102자, 줄바꿈 있음 | 33 | 87 | 45 |
| 같은 글에 테 | 239 | 87 | 78 |

글꼴에 적용할 레이아웃 기능이 있으면 더 걸립니다. 위의 데모 글꼴(레벨업)에는 그런 기능이 없습니다.

| 줄바꿈 있는 글 | MSDF 글자 |
|---|---|
| 영어 102자, 레벨업(적용할 기능 없음) | 47 |
| 영어 102자, Inter(커닝, 문맥에 따른 꼴) | 71 |
| 아랍어 97자, Noto Sans Arabic(글자 잇기, 합자, 오른쪽에서 왼쪽) | 98 |

TextMeshPro와 UI Text는 이 글꼴들로 재지 않았습니다. 둘 다 아랍 글자를 잇지 않습니다.

**그리기 호출.** 테 모양이 열 가지인 글자 40개를 그릴 때 UI Text 1번, TextMeshPro 10번(모양마다 재질 프리셋 하나), MSDF 글자 1번입니다.

**GPU.** 1920 x 1080 화면을 28px 글자로 가득 채워 한 번 그리는 시간입니다. 단위는 마이크로초입니다.

| | 꾸밈 없음 | 테 |
|---|---|---|
| UI Text | 12 | 83 |
| TextMeshPro, Mobile 셰이더(기본) | 11 | 14 |
| TextMeshPro, Distance Field 셰이더 | 22 | 23 |
| MSDF 글자 | 26 | 59 |

테의 굵기가 서로 똑같지는 않으니 테 항목은 대략만 비교하세요.

같은 화면에 효과를 켜면 더 걸립니다.

| 효과 | 마이크로초 |
|---|---|
| MSDF 글자, 오로라 채움 | 44 |
| MSDF 글자, 홀로그램 채움 | 56 |
| MSDF 글자, 오로라 3px 글로우 | 128 |
| MSDF 글자, 홀로그램 3px 글로우 | 138 |
| TextMeshPro, Distance Field 셰이더의 글로우 | 35 |
| 화면을 가득 채운 리퀴드 글라스 패널 | 297 |

TextMeshPro의 글로우는 움직이지 않는 한 가지 색이고, 글자와 한 번에 그리기 때문에 앞 글자 위에도 빛이 덮입니다. MSDF 글자는 글로우를 글 전체 밑에 따로 한 겹 깝니다. 글 속 그림을 쓰지 않는 글은 그림을 읽지 않는 셰이더 변형으로 그려서, 그 비용을 내지 않습니다.

속도는 M5 Max의 macOS 플레이어(Mono, 릴리스)에서 쟀습니다. 여섯 번 잰 값의 중앙값입니다. 다른 프로그램이 같이 돌고 있었습니다. 휴대폰에서는 재지 않았습니다. TextMeshPro는 Unity 6000.2.10f1에 든 uGUI 2.0.0의 것입니다. 다시 재는 방법은 [개발](#개발)에 있습니다.

## 확인한 환경

- macOS의 Unity 6000.2.10f1에서 Built-in 파이프라인으로 확인했고, macOS 플레이어도 빌드해서 돌려 봤습니다.
- URP 17.2에서는 0.2 버전으로 테스트를 통과했습니다.
- 셰이더는 Direct3D 11, Vulkan, OpenGL ES 3, OpenGL Core, iOS의 Metal용으로 경고 없이 컴파일되지만, 거기서 돌려 보지는 않았습니다.
- 커닝은 글꼴 다섯 개(그중 하나는 예전 kern 표만 있습니다)의 모든 ASCII 글자 쌍에서 CoreText와 같습니다.
- 모양 잡기는 Noto Sans Arabic, Noto Sans Thai, Inter로 쓴 아랍어, 태국어, 라틴, 키릴 문자 열 줄에서 CoreText와 글리프 하나하나까지 같습니다.
- 양방향 알고리즘은 예제로 확인했고, 유니코드의 적합성 시험(conformance test)으로는 확인하지 않았습니다.
- 휴대폰, HDRP, XR에서는 확인하지 않았습니다.

## 개발

이 저장소는 두 패키지를 담은 Unity 프로젝트입니다. Unity로 열어서 고치면 됩니다.

- 테스트: **Window > General > Test Runner**의 Edit Mode
- 데모: `Assets/Demo`의 장면들. **Demo > Rebuild Scenes and Pictures**로 장면과 위의 그림을 다시 만듭니다. 움직이는 그림은 명령줄에서 `-effectFrames <폴더>`로 뽑은 장면들로 만듭니다.
- 벤치마크: 먼저 TMP Essential Resources를 가져옵니다(git이 무시합니다). 정확도는 에디터에서 **Demo > Benchmark > Accuracy**로 잽니다. 속도는 **Demo > Benchmark > Build Speed Player**로 `Builds/Speed.app`을 만들고 `-out <파일>`을 붙여 실행하면, 표를 그 파일에 쓰고 닫힙니다.

## 라이선스

[MIT](LICENSE)입니다.

- 거리장 생성기는 Viktor Chlumsky의 [msdfgen](https://github.com/chlumsky/msdfgen)(MIT)을 C#으로 옮긴 것입니다([고지](Packages/com.zaffre001.msdftext/Third%20Party%20Notices.md)).
- 양방향 알고리즘과 아랍 글자의 표는 유니코드 문자 데이터베이스에서 왔습니다([고지](Packages/com.zaffre001.msdftext/Third%20Party%20Notices.md)).
- 데모 글꼴은 SIL Open Font License를 따르고, 패키지에는 들어 있지 않습니다. 하다 타입 파운드리의 레벨업([라이선스](Assets/Demo/Fonts/LevelUp-LICENSE.txt)), The Inter Project Authors의 Inter([라이선스](Assets/Demo/Fonts/Inter-LICENSE.txt)), The Noto Project Authors의 Noto Sans Arabic과 Noto Sans Thai([아랍](Assets/Demo/Fonts/NotoSansArabic-LICENSE.txt), [태국](Assets/Demo/Fonts/NotoSansThai-LICENSE.txt))입니다.
