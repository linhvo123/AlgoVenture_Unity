using AlgoVenture.Core;
using TMPro;
using UnityEngine;
using static AlgoVenture.UI.ProfileUi;
using static AlgoVenture.Features.WorldMap.MapBranchView;

namespace AlgoVenture.Features.WorldMap
{
    internal sealed partial class SandboxBoard
    {
        private static readonly Color32 MergeGuide = new(77, 62, 139, 255);
        private static readonly Color32 MergeEmpty = new(166, 153, 238, 255);
        private static readonly Color32 MergeActive = new(255, 188, 84, 255);
        private static readonly Color32 MergeResult = new(158, 232, 194, 255);

        private void DrawMerge(SandboxFrame frame, bool compact, bool animate, float speed)
        {
            var state = frame.Sort.Merge;
            float width = _drawing.rect.width, height = _drawing.rect.height;
            bool narrow = compact || width < 470;
            float gap = narrow ? 4 : 7;
            float groupGap = narrow ? 11 : 23;
            // Budget space for the widest split so the cards stay the same width as groups change.
            int count = frame.Values.Length;
            float tile = Mathf.Min(narrow ? 62 : 78, (width - 16 - groupGap * (count - 1)) / count);
            float pitch = tile + gap;
            float Span(int n) => n * pitch - gap;

            if (!state.IsMerging)
            {
                float groupWidth = tile * count + gap * (count - state.Groups.Count) + groupGap * (state.Groups.Count - 1);
                float cardHeight = Mathf.Min(66, tile, height - 14);
                float y = (height - cardHeight - 8) / 2;
                float x = (width - groupWidth) / 2;
                foreach (var group in state.Groups)
                {
                    for (int i = 0; i < group.Count; i++)
                    {
                        int index = group.Start + i;
                        PlaceMergeCard(frame.Ids[index], frame.Values[index], x + i * pitch, y, tile, cardHeight,
                            frame.Done ? MergeResult : (Color)Gold, animate, speed);
                    }
                    MergeMark("Sublist", x, y + cardHeight + 6, Span(group.Count), 3, MergeGuide);
                    x += Span(group.Count) + groupGap;
                }
                return;
            }

            int left = state.Middle - state.Start, right = state.End - state.Middle, total = left + right;
            float captionHeight = height < 100 ? 16 : 19;
            float rowGap = height < 100 ? 9 : 18;
            float card = Mathf.Min(63, tile, (height - 2 * captionHeight - rowGap - 8) / 2);
            float stackHeight = 2 * (card + captionHeight) + rowGap;
            float top = (height - stackHeight) / 2;
            float resultX = (width - Span(total)) / 2;
            float splitGap = Mathf.Max(narrow ? 16 : 42, 82 - (Span(left) + Span(right)) / 2);
            float leftX = (width - Span(left) - Span(right) - splitGap) / 2;
            float rightX = leftX + Span(left) + splitGap;
            float sourcesY = top + captionHeight + card + rowGap + captionHeight;
            int movedId = state.OutputIds.Count > 0 && frame.Sort.Accesses.Count > 0
                && frame.Sort.Accesses[frame.Sort.Accesses.Count - 1].Kind == SandboxSortAccessKind.WriteBuffer
                ? state.OutputIds[state.OutputIds.Count - 1] : -1;

            MergeCaption(Local("Nhóm đang ghép", "Merged group"), resultX, top, Span(total), captionHeight);
            for (int i = 0; i < total; i++)
            {
                float x = resultX + i * pitch;
                float y = top + captionHeight;
                if (i < state.OutputIds.Count)
                {
                    int id = state.OutputIds[i];
                    Color color = id == movedId ? MergeActive : MergeResult;
                    PlaceMergeCard(id, frame.Sort.Buffer[i].Value, x, y, tile, card, color, animate, speed);
                }
                else MergeMark("Empty result slot", x, y, tile, card, MergeEmpty);
            }

            DrawRun(state.Start, left, state.LeftTaken, leftX, Local("Nhóm trái", "Left group"));
            DrawRun(state.Middle, right, state.RightTaken, rightX, Local("Nhóm phải", "Right group"));

            void DrawRun(int start, int length, int taken, float x, string label)
            {
                MergeCaption(label, x, sourcesY - captionHeight, Span(length), captionHeight);
                for (int i = 0; i < length; i++)
                {
                    int index = start + i;
                    float slotX = x + i * pitch;
                    if (i < taken) MergeMark("Taken source slot", slotX, sourcesY, tile, card, MergeEmpty);
                    else PlaceMergeCard(frame.Ids[index], frame.Values[index], slotX, sourcesY, tile, card,
                        System.Array.IndexOf(frame.Active, index) >= 0 ? MergeActive : (Color)Gold, animate, speed);
                }
                MergeMark("Sublist", x, sourcesY + card + 5, Span(length), 2, MergeGuide);
            }
        }

        private void PlaceMergeCard(int id, int value, float x, float y, float width, float height, Color color,
            bool animate, float speed)
        {
            var node = Node(id.ToString(), value.ToString());
            node.Find("Fill").GetComponent<SandboxShape>().color = color;
            node.Find("Top highlight").GetComponent<SandboxShape>().color = Color.Lerp(color, Color.white, .6f);
            var label = _labels[node.name];
            label.alignment = TextAlignmentOptions.Center;
            label.fontSize = Mathf.Clamp(Mathf.Min(width * .46f, height * .6f), 9, 31);
            Fill(label.rectTransform, 2);
            Place(node, x, y, width, height, animate, speed);
        }

        private void MergeMark(string name, float x, float y, float width, float height, Color color)
        {
            var image = SandboxShape.Surface(_drawing, name, color, radius: 5);
            Box(image.rectTransform, x, y, width, height);
            image.transform.SetSiblingIndex(0);
            _decorations.Add(image.gameObject);
        }

        private void MergeCaption(string value, float x, float y, float width, float height)
        {
            var caption = Text(_drawing, _heading, value, height <= 16 ? 11 : 13, localize: false);
            caption.name = "Merge group label";
            caption.raycastTarget = false;
            caption.textWrappingMode = TextWrappingModes.NoWrap;
            float labelWidth = Mathf.Max(width, 104);
            Box(caption.rectTransform, x - (labelWidth - width) / 2, y, labelWidth, height);
            _decorations.Add(caption.gameObject);
        }
    }
}
