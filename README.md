# Simple Shader UI

A lightweight, attribute-driven custom material inspector for Unity built-in
pipeline shaders. Group properties into collapsible sections, add tooltips and
help boxes, and attach a banner plus links, all from the shader's `Properties`
block and an optional config asset. No per-shader inspector code.

## Install

Add the DocMe listing to the VRChat Creator Companion (open https://docmevr.github.io/vpm
and press *Add to VCC*), then add **DocMe Simple Shader UI** to your project. Or download
the `.unitypackage` (or the `.zip` for a package folder) from the
[Releases](https://github.com/DocMeVR/SimpleShaderGUI/releases) page and import it
into a Unity 2022.3 project.

DocMe shaders from Booth need this package. Older versions of them put their own copy in
`Assets/DocMe/ShaderUI`. Delete that folder before you add the package, because two copies
don't compile. Both use the same asset ids, so the shaders keep working with the package.

## Setup

1. Add to the bottom of your shader, just before the final `}`:

   ```
   CustomEditor "DocMe.SimpleShaderGUI"
   ```

2. Optional: create a config for the banner and links via
   `Assets > Create > DocMe > Shader UI Config`, then reference it by name from
   the shader's `Properties` block:

   ```
   [HideInInspector][Config(MyConfigName)] _Config ("", Float) = 0
   ```

   The config Inspector has buttons to copy or auto-insert these two lines.

## Shader attributes

| Attribute | Effect |
| --- | --- |
| `[Foldable(Title)]` / `[Foldable(Title, open)]` | Collapsible section on the next property, closed by default; add `open` to expand |
| `[Category(Title)]` | Bold heading above a section |
| `[Tip(text)]` | Tooltip on a property |
| `[Help(text)]` | Info box above a property |
| `[Config(AssetName)]` | Name a Shader UI Config asset for the banner and links |
| `[ShowIf(_Prop)]` / `[ShowIf(_Prop, value)]` | Shows the property only while `_Prop` is not 0, or only while `_Prop` equals `value`. `_Prop` is a Float, Range or Int property, such as a Toggle, ToggleUI or Enum. On the property that carries `[Foldable]`, it shows or hides the whole section, header included |
| `[SectionToggle]` | On the first property of a section, when it is a `[Toggle]`, `[ToggleOff]`, `[ToggleUI]` or plain Float: draws it as a checkbox in the section header, left of the title, with the property's `[Tip]` as its tooltip. Clicking it never opens or closes the section. While it is off, the section's rows are dimmed but stay editable. A `[Help]`, `[Space]` or `[Header]` on that property is not drawn |
| `[NoAlpha]` | On a Color property: its colour field shows no alpha, for a colour whose alpha the shader does not read. Unity knows no drawer by that name, so it prints nothing. The older inspector draws Unity's own colour field and keeps the alpha |
| `[TextInput(_Prop2, _Prop3)]` | On a Vector property: a text field. The text is packed into this property and the Vector properties named in the brackets, which should be `[HideInInspector]`. See below |
| `[VRCFallback]` | On the texture VRChat's fallback shows (`_MainTex`): a **VRChat Fallback** dropdown above it, which picks how players who block custom shaders see the material. See below |

`[TextInput]` lets a shader draw text the user types, without a texture:

```
[TextInput(_Text1, _Text2)] _Text0 ("Text", Vector) = (0, 0, 0, 0)
[HideInInspector] _Text1 ("Text", Vector) = (0, 0, 0, 0)
[HideInInspector] _Text2 ("Text", Vector) = (0, 0, 0, 0)
```

One Vector holds 9 characters, two hold 21 and three hold 33. Letters are stored as capitals; digits, spaces, a heart
and the marks of ASCII 32 to 95 work too, and everything else is left out. For the shader every character is a number
from 0 to 63 (its ASCII code minus 32, a heart is 62). Three of them share one component, `c0 + 64 * c1 + 4096 * c2`,
and the last component of the last Vector is the length. The font is up to the shader.

`[VRCFallback]` sets the material's own `VRCFallback` tag, which VRChat reads before the shader's tag. Put it on
`_MainTex`, the texture VRChat's fallback shows, for example together with the bake button:

```
[VRCFallback] [BakeFallback] _MainTex ("Fallback Image", 2D) = "white" {}
```

The first entry, **Shader default**, removes the material's tag, so the shader's own `"VRCFallback"` tag counts; the
entry names it, or says Standard when the shader has none (VRChat then guesses from the shader's name, and uses
Standard when the name tells it nothing). Then come Hidden (players see nothing), each shader type
(Unlit, Toon, Standard, VertexLit, MobileToon, Matcap, Particle, Sprite) with its look (Opaque, Cutout, Transparent,
Fade) and its sides (One sided, Double sided), and Toon Standard and Toon Standard Outline, which take neither. A tag
the list does not know, set by another tool, shows as Other and stays until you pick another entry. A change writes
every selected material as one undo step. The VRChat SDK removes the material's tag when the material gets another
shader. The older inspector shows the same dropdown.

Attribute arguments accept plain text only (a ShaderLab limitation), so URLs,
paths, and icons live in the config asset and are edited in its Inspector.

A `[ShowIf]` naming a property the shader does not have, or one that holds no
number, is ignored, so the property always shows. A `[SectionToggle]` is ignored
too when its property is not the first of its section, when the property is
neither a Toggle, ToggleOff or ToggleUI nor a plain Float (a Float with no drawer
of its own), or when the property also has a custom drawer or a custom
decorator. Each such mistake is reported once in the Console, with the shader's
name.

With several materials selected, a `[ShowIf]` whose property differs between
them shows its property. Search finds only the properties that show.

A search box at the top of the inspector filters properties live: type to show
only matching properties, each under its section. Prefix the query with `s:` to
search section names instead.

Unity's own attributes work as usual: `[Toggle]`, `[ToggleOff]`, `[ToggleUI]`,
`[Enum]`, `[KeywordEnum]`, `[IntRange]`, `[PowerSlider]`, `[Space]`, `[Header]`,
`[HDR]`, `[NoScaleOffset]`, `[Normal]`, `[PerRendererData]` and `[HideInInspector]`.
Unity's own Enum drawer stops at seven entries, and for a longer `[Enum]` it
prints "Failed to create material drawer Enum" in the Console. For a longer list
write `[Dropdown(...)]` instead, with the same name and value pairs:
`[Dropdown(Round,0,Slit,1,Star,2,...)] _Shape ("Shape", Float) = 0`. The inspector
shows it as a dropdown with every entry; Unity knows no drawer by that name, so it
prints nothing (the older inspector shows a number box there).

## Languages

The inspector can show every text in the creator's language. Each language is one gettext `.po` file, found by its
name anywhere in the project:

- `<ConfigName>.<language>.po` for a shader, where `<ConfigName>` is the name in the shader's `[Config(...)]`, for
  example `MyShader.en-US.po` and `MyShader.ja-JP.po`.
- `DocMeShaderUI.<language>.po` for the inspector's own texts (search box, right click menu, footer). Japanese ships
  in `Localization/`.

The Language switch at the top of the inspector chooses the language. With NDMF installed (Modular Avatar, Avatar
Optimizer), the choice is shared with NDMF: the inspector follows the language picked there, and the switch changes
NDMF's language too. Without NDMF the switch keeps its own setting. Either way the choice is stored per user, never in
a project file. The switch shows whenever a second language exists, which is always the case: the Shader UI ships
Japanese for its own texts.

| Text | Key |
|---|---|
| Label | `_Prop` |
| Tooltip | `_Prop.tip` |
| Help box | `_Prop.help` |
| Dropdown entry | `_Prop.opt.<English entry>` |
| `[Header]` title | `_Prop.header` |
| Section title | `section.<Foldable name>` |
| Section help, shown as the title's tooltip | `section.<Foldable name>.help` |
| Category | `category.<Category name>` |
| Link label or link box title | `link.<text>` |

Labels, section titles and entries keep their English in the shader. Tooltips and help can live in the English file
`<ConfigName>.en-US.po` instead of `[Tip]` and `[Help]`, so they can hold commas and full stops; the English file wins
where both exist. A text a language lacks shows in English. Property names, keywords and section names never change
with the language, so `[ShowIf]`, section switches and the config's section settings keep working. The classic
inspector shows dropdown entries and `[Header]` titles the way Unity draws them, in English.

### Keeping language files current

Right click the shader and pick **DocMe Shader UI > Update Language Files**. It creates the English file when there is
none (taking over the `[Tip]` and `[Help]` texts), adds every new key to each language with its English in a `#. en:`
comment, marks a translation whose English changed as `#, fuzzy` (the old English stays in `#. was:`), keeps the
inspector's order and moves keys no setting uses any more to the end as obsolete entries. It never deletes a
translation. An outdated translation shows in English until someone updates it and removes the `fuzzy` flag.

To add a language, create a file such as `MyShader.ko-KR.po` that starts with these three lines, then run Update
Language Files:

```
msgid ""
msgstr ""
"Language: ko-KR\n"
```

Unity reads every `.po` file itself when it imports it, and prints "File couldn't be read" for an empty file or one
without the `Language` line. Poedit and other gettext editors open the files. A new file gets the header
`X-DocMe-Reviewed: no`, which shows a short note under the Language switch; set it to `yes` once a native speaker has
read the file. Once a file has shipped, keep its name: an update package cannot delete the old file.

### Texts of the inspector itself

Every text of the inspector goes through `Ui("ui.key", "English text")` or `UiFormat(...)` with plain string
literals: Update Language Files reads those calls from the code to fill `DocMeShaderUI.<language>.po`. Write whole
sentences with `{0}` placeholders, never sentences glued together from parts.

## Lock at upload

A shader with many features carries the code of all of them, also of the ones a
material has switched off. One tag in the SubShader lets avatars upload without
that weight:

```
SubShader
{
    Tags { "RenderType"="Opaque" "DocMeLock"="True" }
```

At upload every material of a tagged shader gets a copy of the shader with its
switches, choices and other whole numbers written in, so the compiler leaves out
everything that is off. A shader without the tag always uploads as it is.

- **Nothing to press and nothing to undo.** It happens on the copy of the avatar
  that the VRChat SDK makes. Materials, animations and the scene don't change. It
  needs the VRChat Avatars SDK and runs for PC uploads only.
- **Animated settings keep working.** Every setting an animation of the avatar
  moves is left alone, whether the animation is your own or comes from VRCFury,
  Modular Avatar or AvatarDoc. The lock runs after those tools and after
  d4rkAvatarOptimizer, so it sees what they made.
- **Settings no animation in the avatar moves**, but something else will: right
  click the setting and pick **Keep animatable**. A green bar on the right marks it.
- **One material without the lock:** switch off **Lock At Upload** at the bottom
  of its inspector.
- **A copy that does not compile** is not used. The material uploads with its
  normal shader and the Console says why.
- **Upload time.** The first upload after you switch a feature on or off compiles
  the new copy. For a big shader that takes a minute or more. Colors and sliders
  in between stay normal settings, so changing them compiles nothing, and later
  uploads reuse the copy. The copies are in `Assets/DocMe Generated/Locked Shaders`.
  You can delete them at any time. One that no upload used for 30 days goes by itself.

When you write a shader for it:

- A setting is written in where it is declared in a line of its own, such as
  `float _Amount;` or `float4 _Tint;`. In a constant buffer or behind a macro it
  stays a setting.
- Textures, their `_ST` values, settings used in render states (`Cull [_Cull]`),
  `[PerRendererData]`, `[Gamma]` and names that start with `_VRChat` stay settings.
- Keywords from `shader_feature` and `multi_compile_local` are fixed to what the
  material has. `multi_compile` stays, because a world can set those.
- `multi_compile_fwdbase` compiles everything twice, with and without `LIGHTPROBE_SH`. If your
  code never asks for that keyword, `#pragma skip_variants LIGHTPROBE_SH` halves the first upload.
- A shader that writes to one of its own settings does not compile when locked.
- A material that an animation swaps in keeps its normal shader.

## How the inspector draws

The material inspector is built with UI Toolkit. `SimpleShaderGUI` places its
view right below the material header in the Inspector, so it works under Unity's
own Material editor and under Poiyomi's alike, and every shader that names
`DocMe.SimpleShaderGUI` gets it without any change to the shader.

- **Your own drawers keep working.** A custom decorator (such as a button that
  bakes a texture) draws with Unity's classic code in its own strip right above
  the property, which keeps its new field. A property with a custom property
  drawer is drawn whole by Unity's classic code inside the new inspector. Either
  way the drawer works exactly as before, including anything it does while it draws.
- **Fallback picture for VRChat.** `[BakeFallback]` on a texture property (usually
  `_MainTex`) adds a **Bake Fallback Picture** button. It renders the material on a
  flat quad that spans its UV square and saves `<Material>_Fallback.png` next to the
  material with a transparent background, then puts it into that property: with the
  shader's `"VRCFallback"="UnlitCutout"` tag, players who block custom shaders see it
  cut out at the same size as the real shader. While it renders, the global
  float `_DocMeBaking` is 1: a shader that supports baking freezes its animations then
  and draws a soft outline. Only shaders that carry the attribute show the button.
  `[VRCFallback]` on the same property picks the fallback per material instead of per shader.
- **Light like the face.** `[CopyFaceLight]` on a property adds a **Copy From Face** button. Its menu lists the
  avatar's lilToon and Poiyomi materials, the face first, and writes the chosen one's light settings into the
  shader's `_FL_` properties: brightness limits, monochrome, as unlit and the shadow. `_FL_On` is switched on with
  them. Only shaders that carry the attribute show the button.
- **Undo and multi select** behave as in Unity's inspector: every change goes
  through the same material properties Unity hands to the inspector. Selecting
  several materials shows differing values as mixed, and a change writes all of them.
- **Animation window.** While the Animation window previews or records and the
  material is shown under a renderer, the older inspector draws instead, so the
  animated values, the keyed field colours and the right click Add Key menu are
  Unity's own. The new inspector comes back when the preview ends.
- **Read only materials** (in a package, inside a model, locked by version control)
  stay read only. Where Unity disables the whole inspector for such a material,
  the older inspector draws instead, so its sections still open.
- **Material variants.** A property the parent material locked (Lock in children)
  is read only in the variant.
- **Right click menus.** Right click a property's name for Copy, Paste and Reset
  to default, or a section header for Copy section, Paste section, Reset section
  to defaults, Expand all sections and Collapse all sections. Copy puts readable
  text on the clipboard: the shader's name and each property's name, type and
  value. Paste is greyed out unless the clipboard holds a value that fits: Float
  and Range values paste into each other; Int, colour, vector and texture values
  only into their own type. Paste section writes
  every property the clipboard holds that the section has, matched by name and
  type, and skips the rest, so values also move between materials of different
  shaders that share property names. Reset uses the shader's defaults. Each action
  is one undo step named after it, and switches keywords as typing would. On a
  read only material only Copy and the fold items work. A text box keeps its own
  Cut, Copy and Paste menu. A shader with the `DocMeLock` tag adds **Keep
  animatable** (see Lock at upload).
- **Changed marks.** A small green bar in the left margin marks every property
  whose value differs from the shader's default, and every section header with
  such a property inside. A texture counts as changed when a texture is set, or
  when its Tiling or Offset differ. The bar's tooltip says "Changed from the
  shader's default".
- **Fold states carry over.** Sections and link boxes remember open or closed
  per user under the same keys as before.
- **Classic inspector.** The switch at the bottom of the inspector, below Render
  Queue, GPU Instancing, Double Sided Global Illumination and Lock At Upload, goes back to the
  older inspector for every DocMe shader material. The older inspector shows the
  same switch at its bottom to come back.
- **Automatic fallback.** Where the new inspector cannot be placed (a tool window
  that draws a material itself, a future Unity version that changed the way it is
  placed, or another tool's error that keeps it from being placed in time), the
  older inspector draws instead, so a material always shows. If the new inspector
  fails while it shows, the older inspector takes over for that material, with
  one line in the Console. A custom drawer that throws while it draws is left out,
  also with one line, and the rest of the inspector keeps working.
- **Both inspectors** read the same layout: `[ShowIf]` and `[SectionToggle]` work
  in the older inspector too. The right click menus and the changed marks are in
  the new inspector only.

## Example

`Example/ExampleShader.shader` with `Example/ExampleConfig.asset` shows every
feature together. Assign the shader to a material and open it.

## Files

The code compiles in its own assemblies: `DocMe.ShaderUI` (runtime, from
`DocMe.ShaderUI.asmdef`) and `DocMe.ShaderUI.Editor` (from `Editor/DocMe.ShaderUI.Editor.asmdef`).
Code added under this folder cannot use types from
Assembly-CSharp or Assembly-CSharp-Editor (scripts outside an assembly definition);
the other way round works, since both assemblies are referenced automatically.

- `SimpleShaderConfig.cs`: config ScriptableObject (banner, links, section links).
- `Editor/SimpleShaderGUI.cs`: the ShaderGUI the shaders name; it places the view, and draws the classic inspector when the view cannot show.
- `DocMe.ShaderUI.asmdef`, `Editor/DocMe.ShaderUI.Editor.asmdef`: the two assemblies.
- `Editor/AssemblyInfo.cs`: lets a test assembly see the internal classes.
- `Editor/ShaderInspectorMount.cs`: places one view per material editor and removes it again.
- `Editor/ShaderImportWatcher.cs`: rebuilds an open inspector when its shader file is reimported.
- `Editor/ShaderInspectorView.cs`: the UI Toolkit inspector (banner, search, sections, link boxes, footer).
- `Editor/ShaderPropertyFields.cs`: one field per property type and attribute, plus the bridge for custom drawers.
- `Editor/ShaderLayout.cs`: reads the attributes above; both inspectors use it.
- `Editor/ShaderValue.cs`: property values and shader defaults for Copy, Paste, Reset and the changed marks, and the clipboard text.
- `Editor/ShaderUiServices.cs`: fold states and the Classic switch, the clipboard, config lookup, icons, links.
- `Editor/ShaderInspector.uss`: the look.
- `Editor/SimpleShaderConfigEditor.cs`: config Inspector with wiring helpers.
- `Editor/SectionNameDrawer.cs`: section-name dropdown for config fields.
- `Editor/BakeFallbackDecorator.cs`: the `[BakeFallback]` button and the picture it renders.
- `Editor/CopyFaceLightDecorator.cs`: the `[CopyFaceLight]` button, how it finds the face and which settings it reads.
- `Editor/VRCFallbackDecorator.cs`: the `[VRCFallback]` entries and tag, and its dropdown in the older inspector.
- `Editor/Lock/LockBeforeUpload.cs`: starts the lock when the VRChat SDK builds an avatar.
- `Editor/Lock/ShaderLocker.cs`: picks the materials and settings, writes the locked shaders and checks that they compile.
- `Editor/Lock/ShaderLockSource.cs`: turns a shader and its includes into the locked text.

## License

MIT. You may use it, change it and build on it, also in something you sell. Keep the copyright notice with it, that is the
credit to DocMe (https://github.com/DocMeVR). The full text is in `LICENSE.md`.
