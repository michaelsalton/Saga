using Saga.Gameplay;
using System;
using UnityEngine.UIElements;

namespace Saga.UI
{
    public class SettingsPage : UIScreen
    {
        readonly GameSettings settings;

        // opens in the middle with the categories still showing on the left
        public override bool KeepsScreenBelowShown => true;

        // opens with nothing selected: focus stays on the category that opened it, beside the page, and the description panel stays empty
        // until the player moves into a row. The page's first row is still marked default-focus, for when focus has to land in the page
        protected override Focusable DefaultFocus => null;

        // reset copies this page's settings out of the defaults it's handed, so it can't touch other pages
        public SettingsPage(VisualTreeAsset template, object dataSource, GameSettings settings, Action<GameSettings> reset) : base(template)
        {
            this.settings = settings;
            // only its rows, actions and description catch the mouse; the rest of the screen lets clicks through to the categories underneath
            Root.pickingMode = PickingMode.Ignore;
            Root.Query<MenuPanel>().ForEach(panel => panel.pickingMode = PickingMode.Ignore);
            // straight under the panel rather than inside the template instance that brought it in, so it sits in the same spot on every page,
            // the bottom bar's right; Back is hidden there, since the categories' Back already sits at the bar's left
            var menuPanel = Root.Q<MenuPanel>();
            var actions = Root.Q(className: MenuActions.UssClassName);
            if (menuPanel != null && actions != null) menuPanel.hierarchy.Add(actions);
            // every control binds to the page's data source
            Root.dataSource = dataSource;
            Root.Q<Button>("reset").clicked += () => reset(GameSettings.CreateDefaults());
            Root.Q<Button>("back").clicked += Close;
        }

        protected override void OnOpened() => Root.Q<MenuPanel>()?.ClearInfo();

        // every exit lands here: the Back button, Cancel, and a full close from the pause key.
        // the setters already applied each change as it happened; this writes them to disk once per visit instead of once per slider tick
        protected override void OnClosed() => settings.Save();
    }
}
