using System;
using System.Collections.Generic;
using System.Globalization;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    // the game menu's map: the world map's image filling the space between the bars, panned by drag or right stick and zoomed by wheel or triggers,
    // with the locations down the left (the map's markers; ones not found yet show as "????") and the picked one's details on the right
    public class MapTab
    {
        const string MarkerClass = "map__marker";
        const string MarkerIconClass = "map__marker-icon";
        const string MarkerLabelClass = "map__marker-label";
        const string SelectedMarkerClass = "map__marker--selected";
        const string DraggingClass = "map__viewport--dragging";
        // the list shares the journal's look: the same entry lines, arrow and ruled heading
        const string EntryClass = "journal__entry";
        const string SelectedEntryClass = "journal__entry--selected";
        const string UnknownName = "????";

        // multiplied per wheel notch, so each notch feels the same at any zoom
        const float ZoomPerScrollNotch = 1.2f;
        // doublings per second with a trigger held all the way
        const float ZoomDoublingsPerSecond = 1.5f;
        const float PanPixelsPerSecond = 1100f;
        const float StickDeadZone = 0.15f;
        // how quickly the map slides to a picked location; higher is snappier
        const float GlideRate = 10f;

        readonly WorldMap map;
        readonly Func<bool> isActive;
        readonly VisualElement viewport;
        readonly VisualElement canvas;
        readonly ScrollView list;
        readonly Label headingLabel;
        readonly Label countLabel;
        readonly VisualElement details;
        readonly Label titleLabel;
        readonly Label subtitleLabel;
        readonly Label bodyLabel;
        // the map element drawn for each listed location, so picking one can highlight it
        readonly Dictionary<MapMarker, VisualElement> markerElements = new();

        // 1 is the furthest out, where the map just covers the viewport; WorldMap.MaxZoom is as far in as it goes
        float zoom = 1f;
        // the canvas's top-left corner in viewport pixels
        Vector2 offset;
        // the view is centred again on the first layout after Fill, once the viewport has a size
        bool needsReset = true;
        int dragPointer = -1;
        Vector2 lastDragPosition;
        // outlives Fill, so the map reopens on the location the player last picked
        MapMarker selected;
        MenuButton selectedEntry;
        // the map point (0..1, bottom-left origin) the view is sliding to centre on; null once it arrives or the player takes over
        Vector2? glideTo;
        // the zoom the glide ends at
        float glideZoom = 1f;

        public MapTab(VisualElement tab, WorldMap map, Func<bool> isActive)
        {
            this.map = map;
            this.isActive = isActive;
            viewport = tab.Q(className: "map__viewport");
            canvas = tab.Q(className: "map__canvas");
            canvas.style.backgroundImage = map.Image;
            canvas.pickingMode = PickingMode.Ignore;
            var shade = tab.Q(className: "map__shade");
            if (shade != null) shade.style.backgroundImage = ShadeTexture;
            list = tab.Q<ScrollView>(className: "map__list");
            headingLabel = tab.Q<Label>(className: "map__heading");
            countLabel = tab.Q<Label>(className: "map__count");
            details = tab.Q(className: "map__details");
            titleLabel = tab.Q<Label>(className: "map__title");
            subtitleLabel = tab.Q<Label>(className: "map__subtitle");
            bodyLabel = tab.Q<Label>(className: "map__body");

            // focusable so the tab has somewhere for focus to land when no location is listed yet
            viewport.focusable = true;
            viewport.RegisterCallback<NavigationMoveEvent>(OnNavigationMove);
            viewport.RegisterCallback<GeometryChangedEvent>(_ => OnViewportResized());
            viewport.RegisterCallback<WheelEvent>(OnWheel);
            viewport.RegisterCallback<PointerDownEvent>(OnPointerDown);
            viewport.RegisterCallback<PointerMoveEvent>(OnPointerMove);
            viewport.RegisterCallback<PointerUpEvent>(OnPointerUp);
            viewport.RegisterCallback<PointerCaptureOutEvent>(_ => EndDrag());
            list?.RegisterCallback<FocusInEvent>(focusEvent =>
            {
                if (focusEvent.target is VisualElement item) list.ScrollTo(item);
            });
            // element-scheduled, so it only ticks while the menu is attached to a panel
            viewport.schedule.Execute(Tick).Every(0);
        }

        static string Upper(string text) => text?.ToUpper(CultureInfo.CurrentCulture);

        // each open: locations found since last time appear, and the view starts at the map's start zoom on the picked location, or the middle
        public void Fill()
        {
            canvas.Clear();
            markerElements.Clear();
            list?.Clear();
            selectedEntry = null;
            viewport.RemoveFromClassList(UIScreen.DefaultFocusClass);

            int total = 0;
            int found = 0;
            MenuButton firstEntry = null;
            foreach (var marker in MapMarker.Active)
            {
                if (marker == null) continue;
                var point = map.ToMap(marker.transform.position);
                if (!WorldMap.IsOnMap(point)) continue;
                total++;
                if (!marker.IsRevealed)
                {
                    AddEntry(null);
                    continue;
                }
                found++;
                var element = BuildMarker(marker, point);
                canvas.Add(element);
                markerElements[marker] = element;
                var entry = AddEntry(marker);
                firstEntry ??= entry;
            }

            // falls back to English until Saga > Localization > Add Missing SagaUI Strings has added the entry
            if (headingLabel != null) headingLabel.text = Upper(UIStrings.TryGet("map.locations", out var heading) ? heading : "Locations") + ":";
            if (countLabel != null) countLabel.text = $"{found}/{total}";
            // GameMenuScreen.FocusTarget looks for this class; the map itself when there's nothing to list
            ((VisualElement)firstEntry ?? viewport).AddToClassList(UIScreen.DefaultFocusClass);

            // a location that left the list (another scene, or a new game) clears the details
            if (selected != null && !markerElements.ContainsKey(selected)) selected = null;
            ShowDetails(selected);
            if (selected != null) markerElements[selected].AddToClassList(SelectedMarkerClass);

            // zoomed in, so the view has room to pan: at 1 the image only just covers the viewport and Clamp holds it still
            zoom = map.StartZoom;
            glideTo = null;
            // hidden behind another tab the viewport has no size yet; the first layout once it shows does the reset
            needsReset = true;
            OnViewportResized();
        }

        // null adds a location not found yet: a "????" line that can't be picked
        MenuButton AddEntry(MapMarker marker)
        {
            if (list == null) return null;
            var entry = new MenuButton { text = marker != null ? Upper(marker.Label) : UnknownName };
            // a plain line of text, styled like the journal's entries instead of the shared text-button look
            entry.RemoveFromClassList(MenuButton.UssClassName);
            entry.RemoveFromClassList(Button.ussClassName);
            entry.AddToClassList(EntryClass);
            var arrowClip = new VisualElement { pickingMode = PickingMode.Ignore };
            arrowClip.AddToClassList("journal__marker");
            var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList("journal__marker-arrow");
            arrowClip.Add(arrow);
            entry.Add(arrowClip);
            list.Add(entry);
            if (marker == null)
            {
                entry.SetEnabled(false);
                entry.focusable = false;
                return null;
            }
            if (marker == selected)
            {
                selectedEntry = entry;
                entry.AddToClassList(SelectedEntryClass);
            }
            // like the journal, moving focus only highlights; a click or submit picks the location
            entry.clicked += () => Select(marker, entry);
            UIScreen.RegisterMenuItem(entry);
            return entry;
        }

        void Select(MapMarker marker, MenuButton entry)
        {
            selectedEntry?.RemoveFromClassList(SelectedEntryClass);
            if (selected != null && markerElements.TryGetValue(selected, out var previous)) previous.RemoveFromClassList(SelectedMarkerClass);
            selected = marker;
            selectedEntry = entry;
            entry.AddToClassList(SelectedEntryClass);
            if (markerElements.TryGetValue(marker, out var element)) element.AddToClassList(SelectedMarkerClass);
            ShowDetails(marker);
            glideTo = map.ToMap(marker.transform.position);
            // zoomed out to where there's no room to pan, the view comes back in so the slide is visible; zoomed further in, it stays
            glideZoom = Mathf.Max(zoom, map.StartZoom);
        }

        void ShowDetails(MapMarker marker)
        {
            if (details == null) return;
            details.style.display = marker != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (marker == null) return;
            titleLabel.text = Upper(marker.Label);
            subtitleLabel.text = Upper(marker.Subtitle);
            subtitleLabel.style.display = string.IsNullOrEmpty(marker.Subtitle) ? DisplayStyle.None : DisplayStyle.Flex;
            bodyLabel.text = marker.Description;
            bodyLabel.style.display = string.IsNullOrEmpty(marker.Description) ? DisplayStyle.None : DisplayStyle.Flex;
        }

        static VisualElement BuildMarker(MapMarker marker, Vector2 point)
        {
            var element = new VisualElement { pickingMode = PickingMode.Ignore };
            element.AddToClassList(MarkerClass);
            // percentages of the canvas, so markers stay pinned to their spot as the canvas grows with zoom while their own size stays put
            element.style.left = Length.Percent(point.x * 100f);
            // the image's top is north, but UI y grows downward
            element.style.top = Length.Percent((1f - point.y) * 100f);

            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList(MarkerIconClass);
            // the default is a diamond drawn in USS; a marker's own icon replaces it
            if (marker.Icon != null)
            {
                element.AddToClassList(MarkerClass + "--custom");
                icon.style.backgroundImage = marker.Icon;
            }
            element.Add(icon);

            // only the picked location's name shows on the map; the list names the rest
            if (!string.IsNullOrEmpty(marker.Label))
            {
                var label = new Label(Upper(marker.Label)) { pickingMode = PickingMode.Ignore };
                label.AddToClassList(MarkerLabelClass);
                element.Add(label);
            }
            return element;
        }

        Vector2 ViewportSize => new(viewport.layout.width, viewport.layout.height);

        bool HasLayout => !float.IsNaN(viewport.layout.width) && viewport.layout.width > 0f && viewport.layout.height > 0f;

        // the canvas size at zoom 1: the image scaled, keeping its proportions, until it covers the whole viewport; any overflow is panned to
        Vector2 CoverSize()
        {
            var view = ViewportSize;
            var image = map.Image;
            float aspect = image != null && image.height > 0 ? (float)image.width / image.height : 1f;
            return view.x / view.y > aspect ? new Vector2(view.x, view.x / aspect) : new Vector2(view.y * aspect, view.y);
        }

        Vector2 CanvasSize => CoverSize() * zoom;

        // the offset that puts a map point in the middle of the viewport, before clamping
        Vector2 OffsetCentring(Vector2 mapPoint)
        {
            var size = CanvasSize;
            return ViewportSize * 0.5f - new Vector2(mapPoint.x * size.x, (1f - mapPoint.y) * size.y);
        }

        // the map point in the middle of the viewport now; the inverse of OffsetCentring
        Vector2 CentrePoint()
        {
            var size = CanvasSize;
            var fromTopLeft = ViewportSize * 0.5f - offset;
            return new Vector2(fromTopLeft.x / size.x, 1f - fromTopLeft.y / size.y);
        }

        void OnViewportResized()
        {
            if (!HasLayout) return;
            if (needsReset)
            {
                needsReset = false;
                offset = OffsetCentring(selected != null ? map.ToMap(selected.transform.position) : new Vector2(0.5f, 0.5f));
            }
            Apply();
        }

        // the canvas always covers the viewport, so no edge of the map ever shows
        Vector2 Clamp(Vector2 value)
        {
            var view = ViewportSize;
            var size = CanvasSize;
            value.x = Mathf.Clamp(value.x, Mathf.Min(0f, view.x - size.x), 0f);
            value.y = Mathf.Clamp(value.y, Mathf.Min(0f, view.y - size.y), 0f);
            return value;
        }

        void Apply()
        {
            if (!HasLayout) return;
            offset = Clamp(offset);
            var size = CanvasSize;
            canvas.style.left = offset.x;
            canvas.style.top = offset.y;
            canvas.style.width = size.x;
            canvas.style.height = size.y;
        }

        // keeps the map point under pivot (viewport pixels) where it is, so zooming toward the cursor goes where the player is looking
        void ZoomAbout(Vector2 pivot, float factor)
        {
            if (!HasLayout) return;
            float newZoom = Mathf.Clamp(zoom * factor, 1f, Mathf.Max(1f, map.MaxZoom));
            if (Mathf.Approximately(newZoom, zoom)) return;
            var oldSize = CanvasSize;
            var normalized = new Vector2((pivot.x - offset.x) / oldSize.x, (pivot.y - offset.y) / oldSize.y);
            zoom = newZoom;
            var newSize = CanvasSize;
            offset = pivot - new Vector2(normalized.x * newSize.x, normalized.y * newSize.y);
            Apply();
        }

        void Pan(Vector2 pixels)
        {
            offset += pixels;
            Apply();
        }

        void OnWheel(WheelEvent wheelEvent)
        {
            if (wheelEvent.delta.y == 0f) return;
            glideTo = null;
            // wheel toward the player (positive y) zooms out
            float factor = Mathf.Pow(ZoomPerScrollNotch, -Mathf.Sign(wheelEvent.delta.y));
            ZoomAbout(viewport.WorldToLocal(wheelEvent.mousePosition), factor);
            wheelEvent.StopPropagation();
        }

        void OnPointerDown(PointerDownEvent pointerEvent)
        {
            if (pointerEvent.button != 0 || dragPointer >= 0) return;
            glideTo = null;
            dragPointer = pointerEvent.pointerId;
            lastDragPosition = pointerEvent.position;
            viewport.CapturePointer(dragPointer);
            viewport.AddToClassList(DraggingClass);
            pointerEvent.StopPropagation();
        }

        void OnPointerMove(PointerMoveEvent pointerEvent)
        {
            if (pointerEvent.pointerId != dragPointer) return;
            Vector2 position = pointerEvent.position;
            Pan(position - lastDragPosition);
            lastDragPosition = position;
        }

        void OnPointerUp(PointerUpEvent pointerEvent)
        {
            if (pointerEvent.pointerId != dragPointer) return;
            viewport.ReleasePointer(dragPointer);
            EndDrag();
        }

        void EndDrag()
        {
            dragPointer = -1;
            viewport.RemoveFromClassList(DraggingClass);
        }

        // with nothing listed the map holds focus, and the stick mustn't move it off somewhere unseen
        void OnNavigationMove(NavigationMoveEvent moveEvent)
        {
            viewport.focusController?.IgnoreEvent(moveEvent);
            moveEvent.StopPropagation();
        }

        void Tick(TimerState timer)
        {
            // a hidden tab still ticks, so it checks it's the one on screen first
            if (!isActive() || !HasLayout) return;
            // milliseconds since the last tick, so speeds hold steady at any frame rate
            float seconds = timer.deltaTime / 1000f;

            var gamepad = Gamepad.current;
            if (gamepad != null)
            {
                // the left stick moves through the list, so the right one pans
                Vector2 stick = gamepad.rightStick.ReadValue();
                if (stick.magnitude > StickDeadZone)
                {
                    glideTo = null;
                    // pushing right looks further east, so the canvas slides left; up looks north, and UI y grows downward
                    Pan(new Vector2(-stick.x, stick.y) * PanPixelsPerSecond * seconds);
                }

                float trigger = gamepad.rightTrigger.ReadValue() - gamepad.leftTrigger.ReadValue();
                if (Mathf.Abs(trigger) > StickDeadZone)
                {
                    glideTo = null;
                    ZoomAbout(ViewportSize * 0.5f, Mathf.Pow(2f, trigger * ZoomDoublingsPerSecond * seconds));
                }
            }

            if (glideTo is Vector2 point)
            {
                // the same share of the remaining distance each second, whatever the frame rate
                float blend = 1f - Mathf.Exp(-GlideRate * seconds);
                // blended as a map point rather than in pixels, so the view heads straight for the location while the zoom changes underneath it
                var centre = Vector2.Lerp(CentrePoint(), point, blend);
                zoom = Mathf.Lerp(zoom, glideZoom, blend);
                offset = OffsetCentring(centre);
                Apply();
                // against the clamped target, so a location near the edge, which can't reach the middle, still counts as arrived
                var remaining = Clamp(OffsetCentring(point)) - offset;
                if (remaining.sqrMagnitude < 0.25f && Mathf.Abs(zoom - glideZoom) < 0.01f)
                {
                    zoom = glideZoom;
                    offset = OffsetCentring(point);
                    glideTo = null;
                    Apply();
                }
            }
        }

        // black fading in toward the left and right edges, where the list and details sit over the map, and a little toward the top and bottom
        static Texture2D shadeTexture;

        static Texture2D ShadeTexture
        {
            get
            {
                if (shadeTexture != null) return shadeTexture;
                const int size = 128;
                shadeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "Map Shade",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    float fromMiddleY = Mathf.Abs((y + 0.5f) / size - 0.5f) * 2f;
                    float edgeY = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, fromMiddleY)) * 0.6f;
                    for (int x = 0; x < size; x++)
                    {
                        float fromMiddleX = Mathf.Abs((x + 0.5f) / size - 0.5f) * 2f;
                        float edgeX = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.85f, fromMiddleX)) * 0.85f;
                        // a light veil everywhere, deepened at the edges
                        float alpha = 1f - (1f - 0.25f) * (1f - edgeX) * (1f - edgeY);
                        pixels[y * size + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(alpha * 255f));
                    }
                }
                shadeTexture.SetPixels32(pixels);
                shadeTexture.Apply(false, true);
                return shadeTexture;
            }
        }
    }
}
