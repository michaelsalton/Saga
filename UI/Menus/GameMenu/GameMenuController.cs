using System.Collections.Generic;
using Saga.Gameplay;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Saga.UI
{
    [DisallowMultipleComponent]
    public class GameMenuController : MonoBehaviour
    {
        [SerializeField] InputActionAsset controls;
        [SerializeField] UIRoot uiRoot;
        [SerializeField] VisualTreeAsset gameMenuTemplate;
        // the journal's collapsible groups, top to bottom; a note picks one with its Category number, and an empty list shows one flat list
        [Tooltip("Collapsible groups in the Journal tab, top to bottom. A note's Category picks one: 1 is the first. Leave empty for a single flat list.")]
        [SerializeField] List<string> journalCategories = new() { "Type 1", "Type 2" };
        [Tooltip("Collapsible groups in the Glossary tab, top to bottom. An entry's Category picks one: 1 is the first. Leave empty for a single flat list.")]
        [SerializeField] List<string> glossaryCategories = new();
        [Tooltip("Every note in the game, so the Journal lists ones not picked up yet as \"???\". Leave empty to list only collected notes.")]
        [SerializeField] NoteCatalog noteCatalog;
        [Tooltip("Every glossary entry in the game, so the Glossary lists ones not unlocked yet as \"???\". Leave empty to list only unlocked entries.")]
        [SerializeField] GlossaryCatalog glossaryCatalog;
        [Tooltip("The map shown in the Map tab. Leave empty, or give it no image, to hide the tab.")]
        [SerializeField] WorldMap worldMap;

        InputAction openAction;
        GameMenuScreen gameMenu;

        void Awake()
        {
            openAction = controls.FindAction("Player/GameMenu", throwIfNotFound: true);
            var previousTabAction = controls.FindAction("UI/PreviousTab", throwIfNotFound: true);
            var nextTabAction = controls.FindAction("UI/NextTab", throwIfNotFound: true);
            var scrollAction = controls.FindAction("UI/ScrollPage", throwIfNotFound: true);
            gameMenu = new GameMenuScreen(gameMenuTemplate, previousTabAction, nextTabAction, scrollAction, journalCategories, glossaryCategories, noteCatalog, glossaryCatalog, worldMap);
            // built now, invisibly, so the first open has no hitch; the entries themselves still fill in on each open
            uiRoot.Screens.Prewarm(new UIScreen[] { gameMenu });
        }

        void OnValidate()
        {
            NameNewCategories(journalCategories);
            NameNewCategories(glossaryCategories);
        }

        // growing a list in the Inspector copies the last name, so each new entry gets its own generic one instead
        static void NameNewCategories(List<string> categories)
        {
            for (int i = 0; i < categories.Count; i++)
            {
                bool copiedFromAbove = i > 0 && categories[i] == categories[i - 1];
                if (string.IsNullOrWhiteSpace(categories[i]) || copiedFromAbove) categories[i] = $"Type {i + 1}";
            }
        }

        void OnEnable()
        {
            openAction.performed += OnOpenPerformed;
            openAction.Enable();
        }

        void OnDisable()
        {
            openAction.performed -= OnOpenPerformed;
            openAction.Disable();
        }

        void OnOpenPerformed(InputAction.CallbackContext _) => uiRoot.Screens.Push(gameMenu);
    }
}
