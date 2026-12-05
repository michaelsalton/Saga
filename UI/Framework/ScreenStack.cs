using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class ScreenStack
    {
        // on the layer while the mouse is driving: USS highlights what's hovered instead of what's focused
        public const string PointerModeClass = "pointer-mode";

        // a screen's first appearance costs style matching, layout, localized text and font glyphs; this many frames on the panel, invisible, pays that up front
        const int PrewarmFrames = 2;

        readonly List<UIScreen> screens = new();
        // asked for before the panel loaded; warmed as soon as there's a layer to warm them on
        readonly List<UIScreen> prewarmQueue = new();
        // on the layer right now, invisible; a Push in the meantime takes the screen over and makes it visible
        readonly HashSet<UIScreen> warming = new();
        VisualElement layer;
        int lastPushFrame = -1;

        public event Action<bool> BlockingChanged;

        Vector4 safeInsets;

        // margins, in panel units, for every .safe-area element on the open screens; UIRoot keeps it in step with the display
        public Vector4 SafeInsets
        {
            get => safeInsets;
            set
            {
                if (safeInsets == value) return;
                safeInsets = value;
                foreach (var screen in screens) SafeArea.ApplyMargins(screen.Root, safeInsets);
            }
        }

        public UIScreen Top => screens.Count > 0 ? screens[^1] : null;
        public bool IsBlocking => screens.Exists(screen => screen.BlocksGameplayInput);

        public void AttachLayer(VisualElement layerElement)
        {
            layer = layerElement;
            layer.RegisterCallback<NavigationCancelEvent>(OnCancel);
            // trickle-down: settings rows stop left/right from bubbling, and the layer must still see it
            layer.RegisterCallback<PointerMoveEvent>(_ => layer.AddToClassList(PointerModeClass), TrickleDown.TrickleDown);
            layer.RegisterCallback<NavigationMoveEvent>(_ => layer.RemoveFromClassList(PointerModeClass), TrickleDown.TrickleDown);
            layer.RegisterCallback<NavigationSubmitEvent>(_ => layer.RemoveFromClassList(PointerModeClass), TrickleDown.TrickleDown);
            // bubble-up, after the focused row had its turn: a row that spends a direction on its value has already stopped it
            layer.RegisterCallback<NavigationMoveEvent>(WrapAtListEnds);
            // a live reload throws the old layer away; carry any open screens over to the new one
            foreach (var screen in screens) layer.Add(screen.Root);
            // a screen pushed before the panel loaded asked for focus while it had no panel to focus in
            Top?.Show();
            WarmQueued();
        }

        // builds screens' visuals ahead of their first open, so a menu appears on the frame it's asked for instead of a hitch later.
        // what a screen fills in when it opens, like save slots or journal entries, still builds then
        public void Prewarm(IEnumerable<UIScreen> toWarm)
        {
            foreach (var screen in toWarm)
            {
                if (screen != null && !prewarmQueue.Contains(screen)) prewarmQueue.Add(screen);
            }
            if (layer != null) WarmQueued();
        }

        void WarmQueued()
        {
            var batch = new List<UIScreen>();
            foreach (var screen in prewarmQueue)
            {
                // already open, or already warm from an earlier visit
                if (screens.Contains(screen) || screen.Root.panel != null) continue;
                // invisible but still drawn, which is the step that builds text meshes and font atlas glyphs; visibility: hidden would skip it
                screen.Root.style.opacity = 0f;
                // behind everything, so a screen open on top hides it even if a frame is late
                layer.Insert(0, screen.Root);
                warming.Add(screen);
                batch.Add(screen);
            }
            prewarmQueue.Clear();
            if (batch.Count == 0) return;
            int startFrame = Time.frameCount;
            IVisualElementScheduledItem finish = null;
            finish = layer.schedule.Execute(() =>
            {
                if (Time.frameCount - startFrame < PrewarmFrames) return;
                foreach (var screen in batch)
                {
                    // pushed while warming: it's the stack's now, so it stays where it is
                    if (!warming.Remove(screen)) continue;
                    screen.Root.style.opacity = StyleKeyword.Null;
                    screen.Root.RemoveFromHierarchy();
                }
                finish.Pause();
            }).Every(0);
        }

        // Down on the last item goes to the first, and Up on the first to the last
        void WrapAtListEnds(NavigationMoveEvent moveEvent)
        {
            bool down = moveEvent.direction == NavigationMoveEvent.Direction.Down;
            bool up = moveEvent.direction == NavigationMoveEvent.Direction.Up;
            if ((!down && !up) || Top == null || Top.IsCapturingInput) return;
            if (moveEvent.target is not VisualElement from || !Top.Root.Contains(from)) return;
            var items = NavigableItems(Top.Root);
            if (items.Count < 2 || !items.Contains(from)) return;
            Rect fromBound = from.worldBound;
            VisualElement wrapTo = null;
            foreach (var item in items)
            {
                if (item == from) continue;
                Rect bound = item.worldBound;
                // something further on in that direction: ordinary navigation goes there, nothing to wrap
                if (down ? bound.yMin >= fromBound.yMax - 1f : bound.yMax <= fromBound.yMin + 1f) return;
                if (wrapTo == null || IsBetterWrapTarget(bound, wrapTo.worldBound, fromBound, down)) wrapTo = item;
            }
            if (wrapTo == null) return;
            // the focus controller would otherwise act on the same press and find nothing, or something else
            from.focusController?.IgnoreEvent(moveEvent);
            moveEvent.StopPropagation();
            wrapTo.Focus();
            // a long list has to scroll the far end into view, which a gamepad's navigation doesn't do on its own
            wrapTo.GetFirstAncestorOfType<ScrollView>()?.ScrollTo(wrapTo);
            // Focus() from code reports no direction, so the sound player is told this was a move
            UICueEvent.Send(wrapTo, UICue.Move);
        }

        // the far end in the direction of travel's opposite (the top when wrapping down), and in a row of items, the one most nearly in line with where focus was
        static bool IsBetterWrapTarget(Rect candidate, Rect best, Rect from, bool down)
        {
            float candidateEdge = down ? candidate.yMin : -candidate.yMax;
            float bestEdge = down ? best.yMin : -best.yMax;
            if (Mathf.Abs(candidateEdge - bestEdge) > 1f) return candidateEdge < bestEdge;
            return Mathf.Abs(candidate.center.x - from.center.x) < Mathf.Abs(best.center.x - from.center.x);
        }

        static List<VisualElement> NavigableItems(VisualElement root)
        {
            var items = new List<VisualElement>();
            root.Query(className: UIScreen.MenuItemClass).ForEach(item =>
            {
                if (item.canGrabFocus && item.tabIndex >= 0 && IsShown(item, root)) items.Add(item);
            });
            return items;
        }

        // a row on a hidden tab or in a collapsed section keeps its old layout, so its position alone can't say it's gone
        static bool IsShown(VisualElement item, VisualElement root)
        {
            for (var element = item; element != null; element = element.hierarchy.parent)
            {
                if (element.resolvedStyle.display == DisplayStyle.None || element.resolvedStyle.visibility == Visibility.Hidden) return false;
                if (element == root) break;
            }
            return true;
        }

        public void Push(UIScreen screen)
        {
            // pushed mid-warm-up: it was see-through so it could warm unseen
            if (warming.Remove(screen)) screen.Root.style.opacity = StyleKeyword.Null;
            bool wasBlocking = IsBlocking;
            bool swapping = Replaces(screen) && Top != null;
            if (screen.IsOverlay) Top?.CoverWithOverlay();
            else if (screen.KeepsScreenBelowShown) Top?.StayBehind();
            else Top?.Hide(instant: true);
            screens.Add(screen);
            screen.Stack = this;
            screen.NotifyOpened();
            // after OnOpened, which may build content that carries the class
            SafeArea.ApplyMargins(screen.Root, safeInsets);
            // null until the panel's first load; AttachLayer adds whatever was pushed before then
            layer?.Add(screen.Root);
            screen.Show(opening: true, instant: swapping);
            lastPushFrame = Time.frameCount;
            NotifyIfBlockingChanged(wasBlocking);
        }

        public void Pop()
        {
            if (Top == null) return;
            bool wasBlocking = IsBlocking;
            var closing = Top;
            screens.RemoveAt(screens.Count - 1);
            // it stays on the layer while it fades, and a gamepad press then would still land on whatever in it has focus
            if (closing.Root.focusController?.focusedElement is VisualElement focused && closing.Root.Contains(focused)) focused.Blur();
            // backing out of a screen that replaced the one below swaps them back the same way Push swapped them in
            bool swapping = Replaces(closing) && Top != null;
            closing.Leave(() => closing.Root.RemoveFromHierarchy(), instant: swapping);
            closing.NotifyClosed();
            Top?.Show(instant: swapping);
            NotifyIfBlockingChanged(wasBlocking);
        }

        // takes the one below's place rather than sitting over or beside it; swapped in one frame, since cross-fading two menus' frames lets the game flash through
        static bool Replaces(UIScreen screen) => !screen.IsOverlay && !screen.KeepsScreenBelowShown;

        public void PopAll()
        {
            if (Top == null) return;
            bool wasBlocking = IsBlocking;
            // top first, so each screen closes before the one that opened it
            for (int i = screens.Count - 1; i >= 0; i--)
            {
                var closing = screens[i];
                closing.Leave(() => closing.Root.RemoveFromHierarchy());
                closing.NotifyClosed();
            }
            screens.Clear();
            NotifyIfBlockingChanged(wasBlocking);
        }

        void OnCancel(NavigationCancelEvent cancelEvent)
        {
            // the Esc press that opened a screen reaches the UI as Cancel later in the same frame
            if (Time.frameCount == lastPushFrame) return;
            // a screen that handles Back itself sends its own cue; the main menu swallows it and should stay silent
            if (Top != null && !Top.HandleBack())
            {
                Pop();
                UICueEvent.Send(layer, UICue.Back);
            }
            cancelEvent.StopPropagation();
        }

        void NotifyIfBlockingChanged(bool wasBlocking)
        {
            if (IsBlocking != wasBlocking) BlockingChanged?.Invoke(IsBlocking);
        }
    }
}
