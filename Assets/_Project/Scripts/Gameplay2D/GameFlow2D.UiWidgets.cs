using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Luo2.Gameplay2D
{
    public partial class GameFlow2D
    {

        void Header(Transform panel, string en, string zh, float y)
        {
            var plate = Img(panel, headerPlate, new Vector2(0, y),
                            new Vector2(600, 126), sliced: true);
            var t = Label(plate.transform, "", 51, Cream,
                          Vector2.zero, new Vector2(520, 90));
            t.fontStyle = FontStyle.Bold;
            labels.Add((t, en, zh));
        }

        Text StatPlate(Transform panel, Sprite icon, float x)
        {
            var plate = Img(panel, statPlate, new Vector2(x, -15),
                            new Vector2(300, 144), sliced: true);
            Img(plate.transform, icon, new Vector2(-82, 0),
                new Vector2(96, 96));
            return Label(plate.transform, "0", 51, Cream,
                         new Vector2(48, 0), new Vector2(170, 90));
        }

        // volume slider + language chip row (menu & pause settings)
        GameObject SettingsRow(Transform parent, Vector2 topLeft,
                               out Image speakerImg)
        {
            var row = new GameObject("SettingsRow");
            var rt = row.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            bool inPanel = parent.name.Contains("Panel")
                           || topLeft.x < 0;
            if (inPanel)
                Anchor(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                       new Vector2(0, topLeft.y), new Vector2(700, 90));
            else
                Anchor(rt, new Vector2(0, 1), new Vector2(0, 1),
                       topLeft, new Vector2(700, 90));

            speakerImg = Img(rt, iconSpeaker, new Vector2(-310, 0),
                             new Vector2(72, 72));
            var sliderGo = new GameObject("Volume");
            var srt = sliderGo.AddComponent<RectTransform>();
            srt.SetParent(rt, false);
            Anchor(srt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                   new Vector2(-30, 0), new Vector2(440, 54));
            var track = Img(srt, sliderTrack, Vector2.zero,
                            new Vector2(440, 54), sliced: true);
            var fillArea = Rect(srt, "Fill Area");
            Stretch(fillArea, 8, 8);
            var fill = Img(fillArea, sliderFill, Vector2.zero,
                           Vector2.zero, sliced: true);
            Stretch(fill.rectTransform);
            var handleArea = Rect(srt, "Handle Slide Area");
            Stretch(handleArea, 20, 0);
            var knob = Img(handleArea, sliderKnob, Vector2.zero,
                           new Vector2(72, 72));
            var slider = sliderGo.AddComponent<Slider>();
            slider.fillRect = fill.rectTransform;
            slider.handleRect = knob.rectTransform;
            slider.targetGraphic = knob;
            slider.minValue = 0f; slider.maxValue = 1f;
            slider.value = AudioListener.volume;
            slider.onValueChanged.AddListener(SetVolume);

            var chip = ChipButton(rt, new Vector2(285, 0),
                                  new Vector2(180, 90));
            return row;
        }

        void LangChip(RectTransform safe)
        {
            var holder = new GameObject("LangChipHolder");
            var rt = holder.AddComponent<RectTransform>();
            rt.SetParent(safe, false);
            Anchor(rt, new Vector2(1, 1), new Vector2(1, 1),
                   new Vector2(-70, -60), new Vector2(180, 90));
            ChipButton(rt, Vector2.zero, new Vector2(180, 90));
        }

        // The one place menu plates become buttons. Callers only
        // add their art/labels; target + click wiring live here so
        // menu, language chip and update panel cannot drift apart.
        static Button ButtonOn(Image img, Action onClick)
        {
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => onClick());
            return btn;
        }

        Button ChipButton(Transform parent, Vector2 pos, Vector2 size)
        {
            var img = Img(parent, chipPlate, pos, size, sliced: true);
            var btn = ButtonOn(img, ToggleLanguage);
            var icon = Img(img.transform, iconLanguage,
                           new Vector2(-42, 0), new Vector2(62, 62));
            icon.raycastTarget = false;
            var t = Label(img.transform, "EN", 34, Cream,
                          new Vector2(38, 0), new Vector2(96, 60));
            t.raycastTarget = false;
            langChipLabels.Add(t);
            return btn;
        }

        // 9-slice plate + separate icon (menu buttons)
        Button PlateButton(Transform parent, Sprite normal,
            Sprite pressed, Sprite icon, string en, string zh,
            int fontSize, Vector2 topLeft, Vector2 size, Action onClick)
        {
            var img = Img(parent, normal, Vector2.zero, size,
                          sliced: true);
            Anchor(img.rectTransform, new Vector2(0, 1),
                   new Vector2(0, 1), topLeft, size);
            var btn = ButtonOn(img, onClick);
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.spriteState = new SpriteState
                { pressedSprite = pressed, selectedSprite = normal };
            var ic = Img(img.transform, icon,
                         new Vector2(-size.x / 2 + 64, 0),
                         new Vector2(72, 72));
            ic.raycastTarget = false;
            var t = Label(img.transform, "", fontSize, Cream,
                          new Vector2(48, 0),
                          new Vector2(size.x - 150, size.y));
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            labels.Add((t, en, zh));
            return btn;
        }

        // combined art button: icon baked in, scale uniformly,
        // words sit in the blank right-hand area
        Button ComboButton(Transform parent, Sprite normal,
            Sprite pressed, string en, string zh, int fontSize,
            Vector2 pos, Vector2 size, Action onClick)
        {
            var img = Img(parent, normal, pos, size);   // Simple
            var btn = ButtonOn(img, onClick);
            btn.transition = Selectable.Transition.SpriteSwap;
            btn.spriteState = new SpriteState
                { pressedSprite = pressed, selectedSprite = normal };
            var t = Label(img.transform, "", fontSize, Cream,
                          new Vector2(size.x * 0.13f, 0),
                          new Vector2(size.x * 0.68f, size.y));
            t.fontStyle = FontStyle.Bold;
            t.raycastTarget = false;
            labels.Add((t, en, zh));
            return btn;
        }

        // ---------- small builders ----------
        GameObject FullScreen(RectTransform root, string name)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(root, false);
            Stretch(rt);
            return go;
        }

        static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        static void Stretch(RectTransform rt, float padX = 0,
                            float padY = 0)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(padX, padY);
            rt.offsetMax = new Vector2(-padX, -padY);
        }

        static void Anchor(RectTransform rt, Vector2 anchor,
                           Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = anchor; rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        Image Img(Transform parent, Sprite sprite, Vector2 pos,
                  Vector2 size, bool sliced = false,
                  bool stretch = false)
        {
            var go = new GameObject(sprite != null ? sprite.name : "Img");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            if (stretch) Stretch(rt);
            else Anchor(rt, new Vector2(0.5f, 0.5f),
                        new Vector2(0.5f, 0.5f), pos, size);
            var img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            img.preserveAspect = false;
            return img;
        }

        Text Label(Transform parent, string text, int size,
                   Color color, Vector2 pos, Vector2 box)
        {
            var go = new GameObject("Label");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            Anchor(rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                   pos, box);
            var t = go.AddComponent<Text>();
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = TextAnchor.MiddleCenter;
            t.text = text;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = Ink;
            outline.effectDistance = new Vector2(2, -2);
            return t;
        }
    }
}
