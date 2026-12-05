using UnityEditor;
using UnityEngine;
using Unity.Localization;
using Unity.Localization.Editor;

namespace Saga.Tools.Editor
{
    // fills the SagaUI table with every key Saga's menus use and its English text; adds what's missing, never overwrites an edited entry
    public static class SagaStringSeeder
    {

        // key, English (also the fallback for any English locale); option lists are one entry that a stepper's or dropdown's Options property splits on commas (ChoiceDescriptionText on "|"), and {0} {1} are string.Format placeholders
        static readonly (string key, string english)[] Entries =
        {
            ("common.back", "Back"),
            ("common.cancel", "Cancel"),
            ("common.close", "Close"),
            ("common.confirm", "Confirm"),
            ("common.reset", "Reset"),
            ("common.resume", "Resume"),
            ("common.on", "On"),
            ("common.off", "Off"),

            ("menu.continue", "Continue"),
            ("menu.new_game", "New Game"),
            ("menu.load_game", "Load Game"),
            ("menu.settings", "Settings"),
            ("menu.credits", "Credits"),
            ("menu.quit", "Quit"),

            ("pause.title", "Paused"),
            ("pause.save", "Save"),
            ("pause.quit_to_menu", "Quit to Menu"),
            ("pause.quit_confirm_title", "Quit to menu?"),
            ("pause.quit_confirm_body", "Progress since your last save will be lost."),

            ("pause.photo_mode", "Photo Mode"),
            ("photo.title", "Photo Mode"),
            ("photo.fov", "Field of View"),
            ("photo.roll", "Roll"),
            ("photo.exposure", "Exposure"),
            ("photo.contrast", "Contrast"),
            ("photo.saturation", "Saturation"),
            ("photo.vignette", "Vignette"),
            ("photo.depth_of_field", "Depth of Field"),
            ("photo.focus_distance", "Focus Distance"),
            ("photo.aperture", "Aperture"),
            ("photo.time_of_day", "Time of Day"),
            ("photo.resolution", "Resolution"),
            ("photo.take", "Take Photo"),
            ("photo.hide_panel", "Hide Panel"),
            ("photo.open_folder", "Open Photos Folder"),
            ("photo.saved", "Photo saved"),
            ("photo.camera_hints", "Right mouse or right stick: look   WASD or left stick: move   Q/E or triggers: down/up   Space or A: take photo   Tab or Y: show panel"),

            ("settings.display", "Display"),
            ("settings.graphics", "Graphics"),
            ("settings.controls", "Controls"),
            ("settings.key_bindings", "Key Bindings"),
            ("settings.audio", "Audio"),
            ("settings.accessibility", "Accessibility"),
            ("settings.language", "Language"),
            ("language.language", "Language"),
            ("language.language_info", "The language for menus, subtitles and on-screen text. Changes as soon as you pick it; Confirm keeps it."),
            ("settings.open_logs", "Open Log Folder"),
            ("settings.unsaved_title", "Apply changes?"),
            ("settings.unsaved_body", "Some settings on this page have changed but haven't been applied."),
            ("settings.apply", "Apply"),
            ("settings.discard", "Discard"),
            ("settings.keep_title", "Keep these settings?"),
            ("settings.keep_body", "Reverting in {0} seconds."),
            ("settings.keep", "Keep"),
            ("settings.revert", "Revert"),

            ("display.window_mode", "Window Mode"),
            ("display.window_mode_options", "Fullscreen,Borderless,Windowed"),
            ("display.resolution", "Resolution"),
            ("display.vsync", "VSync"),
            ("display.max_frame_rate", "Max Frame Rate"),
            ("display.unlimited", "Unlimited"),
            ("display.brightness", "Brightness"),
            ("display.ui_scale", "UI Scale"),
            ("display.color_filter", "Colour Filter"),
            ("display.color_filter_options", "Off,Protanopia,Deuteranopia,Tritanopia"),
            ("display.color_filter_strength", "Filter Strength"),
            ("display.reduce_flashing", "Reduce Flashing and Shake"),

            ("graphics.texture_quality", "Texture Quality"),
            ("graphics.shadow_quality", "Shadow Quality"),
            ("graphics.quality_options", "Low,Medium,High,Ultra"),
            ("graphics.render_scale", "Render Scale"),
            ("graphics.upscaler", "Upscaler"),
            ("graphics.upscaler_bilinear", "Bilinear"),
            ("graphics.upscaler_fsr1", "FSR 1"),
            ("graphics.upscaler_stp", "STP"),
            ("graphics.upscaler_fsr2", "FSR 2"),
            ("graphics.upscaler_dlss", "DLSS"),
            ("graphics.ambient_occlusion", "Ambient Occlusion"),
            ("graphics.field_of_view", "Field of View"),
            ("graphics.texture_quality_info", "How sharp surfaces look, up close and in the distance. Higher levels use more video memory; if the game stutters when turning or entering new areas, lower this first."),
            ("graphics.texture_quality_options_info", "Quarter-resolution textures, no anisotropic filtering. For graphics cards with little video memory.|Half-resolution textures, 2x anisotropic filtering.|Full-resolution textures, 8x anisotropic filtering.|Full-resolution textures, 16x anisotropic filtering: floors and walls stay sharp even at steep angles."),
            ("graphics.shadow_quality_info", "How far from you shadows are drawn, and how crisp their edges are. Cascades split that distance into bands so nearby shadows stay sharp. One of the more demanding settings on weaker graphics cards."),
            ("graphics.shadow_quality_options_info", "Shadows within 25 m, one cascade, low resolution. Soft, blocky edges.|Shadows within 40 m, two cascades.|Shadows within 50 m, four cascades.|Shadows within 80 m, four cascades, double-resolution shadow maps. Sharpest edges, highest cost."),
            ("graphics.render_scale_info", "The resolution the game renders at, as a share of your display resolution; the upscaler then scales it up to fit. The biggest frame-rate gain available: 75% shades only about 56% of the pixels. At 100% the game renders at full resolution."),
            ("graphics.upscaler_info", "How the image is scaled up from the render scale to your display. Only the upscalers your graphics card supports are listed. At 100% render scale there is nothing to upscale, but STP, FSR 2 and DLSS still smooth jagged edges."),
            ("graphics.upscaler_bilinear_info", "A plain stretch. The cheapest option, but blurry below 100% render scale."),
            ("graphics.upscaler_fsr1_info", "AMD FidelityFX Super Resolution 1. Upscales each frame on its own, then sharpens it. Cheap and runs on almost any graphics card, but does not smooth jagged edges."),
            ("graphics.upscaler_stp_info", "Unity Spatial-Temporal Post-processing. Rebuilds detail from previous frames and smooths jagged edges. Runs on any modern graphics card."),
            ("graphics.upscaler_fsr2_info", "AMD FidelityFX Super Resolution 2. Rebuilds detail from previous frames and smooths jagged edges. Runs on AMD, NVIDIA and Intel graphics cards; can leave faint trails behind fast motion."),
            ("graphics.upscaler_dlss_info", "NVIDIA Deep Learning Super Sampling. Uses AI on the tensor cores of RTX cards to rebuild detail from previous frames; usually the sharpest result at low render scales. NVIDIA RTX cards only."),
            ("graphics.ambient_occlusion_info", "Soft shading in corners, creases and where objects meet the ground, which gives the scene depth. Costs a moderate amount of graphics card time; turn it off for a few extra frames."),
            ("graphics.field_of_view_info", "How much of the world fits on screen, in degrees. A wider view can ease motion sickness, especially on large or close screens; a narrower one makes distant things look bigger."),

            ("controls.mouse_sensitivity", "Mouse Sensitivity"),
            ("controls.stick_sensitivity", "Stick Sensitivity"),
            ("controls.invert_y", "Invert Y"),
            ("controls.crouch", "Crouch"),
            ("controls.sprint", "Sprint"),
            ("controls.hold_toggle_options", "Hold,Toggle"),
            ("controls.vibration", "Vibration"),
            ("controls.head_bob", "Head Bob"),
            ("controls.idle_sway", "Idle Sway"),

            ("audio.master", "Master Volume"),
            ("audio.music", "Music"),
            ("audio.effects", "Effects"),
            ("audio.voice", "Voice"),
            ("audio.interface", "Interface"),
            ("audio.subtitles", "Subtitles"),
            ("audio.sound_captions", "Sound Captions"),
            ("audio.caption_size", "Caption Size"),
            ("audio.caption_size_options", "Small,Medium,Large,Extra Large"),

            ("captions.speech_format", "{0}: {1}"),
            ("captions.sound_format", "[{0}]"),

            ("bindings.keyboard_mouse", "Keyboard & Mouse"),
            ("bindings.gamepad", "Gamepad"),
            ("bindings.press_key", "Press a key"),
            ("bindings.press_button", "Press a button"),
            ("bindings.composite_row", "{0} {1}"),
            ("bindings.part_up", "Forward"),
            ("bindings.part_down", "Back"),
            ("bindings.part_left", "Left"),
            ("bindings.part_right", "Right"),

            // Saga's Player map; a game adds action.<Name> for its own actions
            ("action.Move", "Move"),
            ("action.Look", "Look"),
            ("action.Jump", "Jump"),
            ("action.Sprint", "Sprint"),
            ("action.Crouch", "Crouch"),
            ("action.Walk", "Walk"),
            ("action.Interact", "Interact"),
            ("action.Pause", "Pause"),
            ("action.GameMenu", "Game Menu"),
            ("action.Torch", "Torch"),

            ("game_menu.journal", "Journal"),
            ("game_menu.map", "Map"),
            ("game_menu.glossary", "Glossary"),
            ("game_menu.no_journal", "No journal entries yet"),
            ("game_menu.no_glossary", "No glossary entries yet"),
            ("game_menu.switch_tab", "Switch tab"),
            ("journal.untitled", "Untitled"),
            ("inspect.hints", "Drag or stick: turn   Scroll or triggers: zoom   Esc or B: put down"),
            ("inspect.found", "Found: {0}. Added to your journal."),
            ("journal.select_entry", "Select an entry to read"),
            ("map.hints", "Drag or right stick: pan   Scroll or triggers: zoom"),
            ("map.locations", "Locations"),

            ("loading.continue", "Press any button to continue"),
            ("startup.continue", "Press any button to continue"),

            ("saves.save_title", "Save Game"),
            ("saves.empty", "Empty"),
            ("saves.failed", "Save failed"),
            ("saves.overwrite_title", "Overwrite {0}?"),
            ("saves.overwrite_body", "The save in this slot will be replaced."),
            ("saves.overwrite_action", "Overwrite"),
            ("saves.autosave", "Autosave"),
            ("saves.slot", "Slot {0}"),

            ("notify.game_saved", "Game saved"),
            ("notify.item_collected", "Item collected"),
            ("notify.glossary_entry", "New glossary entry"),
            ("notify.map_location", "Map updated"),
        };

        // French as written in Canada: no space before ? ! ; but one before a colon
        static readonly (string key, string text)[] French =
        {
            ("common.back", "Retour"),
            ("common.cancel", "Annuler"),
            ("common.close", "Fermer"),
            ("common.confirm", "Confirmer"),
            ("common.reset", "Réinitialiser"),
            ("common.resume", "Reprendre"),
            ("common.on", "Activé"),
            ("common.off", "Désactivé"),

            ("menu.continue", "Continuer"),
            ("menu.new_game", "Nouvelle partie"),
            ("menu.load_game", "Charger une partie"),
            ("menu.settings", "Paramètres"),
            ("menu.credits", "Générique"),
            ("menu.quit", "Quitter"),

            ("pause.title", "Pause"),
            ("pause.save", "Sauvegarder"),
            ("pause.quit_to_menu", "Quitter vers le menu"),
            ("pause.quit_confirm_title", "Quitter vers le menu?"),
            ("pause.quit_confirm_body", "Toute progression depuis votre dernière sauvegarde sera perdue."),

            ("pause.photo_mode", "Mode photo"),
            ("photo.title", "Mode photo"),
            ("photo.fov", "Champ de vision"),
            ("photo.roll", "Roulis"),
            ("photo.exposure", "Exposition"),
            ("photo.contrast", "Contraste"),
            ("photo.saturation", "Saturation"),
            ("photo.vignette", "Vignettage"),
            ("photo.depth_of_field", "Profondeur de champ"),
            ("photo.focus_distance", "Distance de mise au point"),
            ("photo.aperture", "Ouverture"),
            ("photo.time_of_day", "Heure de la journée"),
            ("photo.resolution", "Résolution"),
            ("photo.take", "Prendre la photo"),
            ("photo.hide_panel", "Masquer le panneau"),
            ("photo.open_folder", "Ouvrir le dossier des photos"),
            ("photo.saved", "Photo enregistrée"),
            ("photo.camera_hints", "Clic droit ou stick droit : regarder   WASD ou stick gauche : se déplacer   Q/E ou gâchettes : descendre/monter   Espace ou A : prendre la photo   Tab ou Y : afficher le panneau"),

            ("settings.display", "Affichage"),
            ("settings.graphics", "Graphismes"),
            ("settings.controls", "Commandes"),
            ("settings.key_bindings", "Assignation des touches"),
            ("settings.audio", "Audio"),
            ("settings.accessibility", "Accessibilité"),
            ("settings.language", "Langue"),
            ("language.language", "Langue"),
            ("language.language_info", "La langue des menus, des sous-titres et du texte à l'écran. Elle change dès que vous la choisissez; Confirmer la conserve."),
            ("settings.open_logs", "Ouvrir le dossier des journaux"),
            ("settings.unsaved_title", "Appliquer les modifications?"),
            ("settings.unsaved_body", "Certains paramètres de cette page ont été modifiés, mais n'ont pas été appliqués."),
            ("settings.apply", "Appliquer"),
            ("settings.discard", "Abandonner"),
            ("settings.keep_title", "Conserver ces paramètres?"),
            ("settings.keep_body", "Retour aux paramètres précédents dans {0} secondes."),
            ("settings.keep", "Conserver"),
            ("settings.revert", "Rétablir"),

            ("display.window_mode", "Mode d'affichage"),
            ("display.window_mode_options", "Plein écran,Sans bordure,Fenêtré"),
            ("display.resolution", "Résolution"),
            ("display.vsync", "Synchro verticale"),
            ("display.max_frame_rate", "Fréquence d'images max."),
            ("display.unlimited", "Illimitée"),
            ("display.brightness", "Luminosité"),
            ("display.ui_scale", "Taille de l'interface"),
            ("display.color_filter", "Filtre de couleur"),
            ("display.color_filter_options", "Désactivé,Protanopie,Deutéranopie,Tritanopie"),
            ("display.color_filter_strength", "Intensité du filtre"),
            ("display.reduce_flashing", "Réduire les clignotements et les secousses"),

            ("graphics.texture_quality", "Qualité des textures"),
            ("graphics.shadow_quality", "Qualité des ombres"),
            ("graphics.quality_options", "Basse,Moyenne,Haute,Ultra"),
            ("graphics.render_scale", "Échelle de rendu"),
            ("graphics.upscaler", "Mise à l'échelle"),
            ("graphics.upscaler_bilinear", "Bilinéaire"),
            ("graphics.upscaler_fsr1", "FSR 1"),
            ("graphics.upscaler_stp", "STP"),
            ("graphics.upscaler_fsr2", "FSR 2"),
            ("graphics.upscaler_dlss", "DLSS"),
            ("graphics.ambient_occlusion", "Occlusion ambiante"),
            ("graphics.field_of_view", "Champ de vision"),
            ("graphics.texture_quality_info", "La netteté des surfaces, de près comme de loin. Les niveaux élevés utilisent plus de mémoire vidéo; si le jeu saccade quand vous tournez ou entrez dans une nouvelle zone, baissez d'abord ce paramètre."),
            ("graphics.texture_quality_options_info", "Textures au quart de la résolution, sans filtrage anisotrope. Pour les cartes graphiques avec peu de mémoire vidéo.|Textures à la moitié de la résolution, filtrage anisotrope 2x.|Textures en pleine résolution, filtrage anisotrope 8x.|Textures en pleine résolution, filtrage anisotrope 16x : les sols et les murs restent nets même sous un angle prononcé."),
            ("graphics.shadow_quality_info", "La distance jusqu'à laquelle les ombres sont affichées, et la netteté de leurs contours. Les cascades divisent cette distance en bandes pour que les ombres proches restent nettes. L'un des paramètres les plus exigeants pour les cartes graphiques modestes."),
            ("graphics.shadow_quality_options_info", "Ombres jusqu'à 25 m, une cascade, basse résolution. Contours flous et pixélisés.|Ombres jusqu'à 40 m, deux cascades.|Ombres jusqu'à 50 m, quatre cascades.|Ombres jusqu'à 80 m, quatre cascades, cartes d'ombres en double résolution. Contours les plus nets, coût le plus élevé."),
            ("graphics.render_scale_info", "La résolution de rendu du jeu, en proportion de la résolution de votre écran; la mise à l'échelle l'agrandit ensuite pour remplir l'écran. C'est le plus gros gain de fréquence d'images possible : à 75 %, seulement 56 % environ des pixels sont calculés. À 100 %, le jeu est rendu en pleine résolution."),
            ("graphics.upscaler_info", "La façon dont l'image est agrandie de l'échelle de rendu jusqu'à votre écran. Seules les méthodes prises en charge par votre carte graphique sont proposées. À 100 %, il n'y a rien à agrandir, mais STP, FSR 2 et DLSS adoucissent quand même les contours crénelés."),
            ("graphics.upscaler_bilinear_info", "Un simple étirement. L'option la moins coûteuse, mais floue sous 100 % d'échelle de rendu."),
            ("graphics.upscaler_fsr1_info", "AMD FidelityFX Super Resolution 1. Agrandit chaque image séparément, puis l'accentue. Peu coûteux et compatible avec presque toutes les cartes graphiques, mais n'adoucit pas les contours crénelés."),
            ("graphics.upscaler_stp_info", "Unity Spatial-Temporal Post-processing. Reconstitue les détails à partir des images précédentes et adoucit les contours crénelés. Fonctionne sur toutes les cartes graphiques récentes."),
            ("graphics.upscaler_fsr2_info", "AMD FidelityFX Super Resolution 2. Reconstitue les détails à partir des images précédentes et adoucit les contours crénelés. Fonctionne sur les cartes graphiques AMD, NVIDIA et Intel; peut laisser de légères traînées derrière les mouvements rapides."),
            ("graphics.upscaler_dlss_info", "NVIDIA Deep Learning Super Sampling. Utilise l'IA des cœurs Tensor des cartes RTX pour reconstituer les détails à partir des images précédentes; donne généralement le résultat le plus net à faible échelle de rendu. Cartes NVIDIA RTX seulement."),
            ("graphics.ambient_occlusion_info", "Un ombrage doux dans les coins, les plis et là où les objets touchent le sol, qui donne de la profondeur à la scène. Demande un effort modéré à la carte graphique; désactivez-le pour gagner quelques images par seconde."),
            ("graphics.field_of_view_info", "La part du monde visible à l'écran, en degrés. Une vue plus large peut atténuer le mal des transports, surtout sur un écran grand ou proche; une vue plus étroite fait paraître les objets lointains plus grands."),

            ("controls.mouse_sensitivity", "Sensibilité de la souris"),
            ("controls.stick_sensitivity", "Sensibilité des sticks"),
            ("controls.invert_y", "Inverser l'axe Y"),
            ("controls.crouch", "S'accroupir"),
            ("controls.sprint", "Sprinter"),
            ("controls.hold_toggle_options", "Maintenir,Basculer"),
            ("controls.vibration", "Vibrations"),
            ("controls.head_bob", "Balancement de la tête"),
            ("controls.idle_sway", "Oscillation au repos"),

            ("audio.master", "Volume principal"),
            ("audio.music", "Musique"),
            ("audio.effects", "Effets"),
            ("audio.voice", "Voix"),
            ("audio.interface", "Interface"),
            ("audio.subtitles", "Sous-titres"),
            ("audio.sound_captions", "Sous-titres des sons"),
            ("audio.caption_size", "Taille des sous-titres"),
            ("audio.caption_size_options", "Petite,Moyenne,Grande,Très grande"),

            ("captions.speech_format", "{0} : {1}"),
            ("captions.sound_format", "[{0}]"),

            ("bindings.keyboard_mouse", "Clavier et souris"),
            ("bindings.gamepad", "Manette"),
            ("bindings.press_key", "Appuyez sur une touche"),
            ("bindings.press_button", "Appuyez sur un bouton"),
            ("bindings.composite_row", "{0} – {1}"),
            ("bindings.part_up", "Avant"),
            ("bindings.part_down", "Arrière"),
            ("bindings.part_left", "Gauche"),
            ("bindings.part_right", "Droite"),

            ("action.Move", "Se déplacer"),
            ("action.Look", "Regarder"),
            ("action.Jump", "Sauter"),
            ("action.Sprint", "Sprinter"),
            ("action.Crouch", "S'accroupir"),
            ("action.Walk", "Marcher"),
            ("action.Interact", "Interagir"),
            ("action.Pause", "Pause"),
            ("action.GameMenu", "Menu du jeu"),
            ("action.Torch", "Lampe de poche"),

            ("game_menu.journal", "Journal"),
            ("game_menu.map", "Carte"),
            ("game_menu.glossary", "Glossaire"),
            ("game_menu.no_journal", "Aucune entrée de journal pour l'instant"),
            ("game_menu.no_glossary", "Aucune entrée de glossaire pour l'instant"),
            ("game_menu.switch_tab", "Changer d'onglet"),
            ("journal.untitled", "Sans titre"),
            ("inspect.hints", "Glisser ou stick : tourner   Molette ou gâchettes : zoom   Échap ou B : déposer"),
            ("inspect.found", "Trouvé : {0}. Ajouté à votre journal."),
            ("journal.select_entry", "Sélectionnez une entrée à lire"),
            ("map.hints", "Glisser ou stick droit : déplacer   Molette ou gâchettes : zoom"),
            ("map.locations", "Lieux"),

            ("loading.continue", "Appuyez sur n'importe quel bouton pour continuer"),
            ("startup.continue", "Appuyez sur n'importe quel bouton pour continuer"),

            ("saves.save_title", "Sauvegarder la partie"),
            ("saves.empty", "Vide"),
            ("saves.failed", "Échec de la sauvegarde"),
            ("saves.overwrite_title", "Écraser {0}?"),
            ("saves.overwrite_body", "La sauvegarde de cet emplacement sera remplacée."),
            ("saves.overwrite_action", "Écraser"),
            ("saves.autosave", "Sauvegarde automatique"),
            ("saves.slot", "Emplacement {0}"),

            ("notify.game_saved", "Partie sauvegardée"),
            ("notify.item_collected", "Objet récupéré"),
            ("notify.glossary_entry", "Nouvelle entrée de glossaire"),
            ("notify.map_location", "Carte mise à jour"),
        };

        // Spanish as written for players in the United States and Latin America: tú, "mouse", "control"
        static readonly (string key, string text)[] Spanish =
        {
            ("common.back", "Atrás"),
            ("common.cancel", "Cancelar"),
            ("common.close", "Cerrar"),
            ("common.confirm", "Confirmar"),
            ("common.reset", "Restablecer"),
            ("common.resume", "Reanudar"),
            ("common.on", "Activado"),
            ("common.off", "Desactivado"),

            ("menu.continue", "Continuar"),
            ("menu.new_game", "Nueva partida"),
            ("menu.load_game", "Cargar partida"),
            ("menu.settings", "Configuración"),
            ("menu.credits", "Créditos"),
            ("menu.quit", "Salir"),

            ("pause.title", "Pausa"),
            ("pause.save", "Guardar"),
            ("pause.quit_to_menu", "Salir al menú"),
            ("pause.quit_confirm_title", "¿Salir al menú?"),
            ("pause.quit_confirm_body", "Se perderá el progreso desde tu último guardado."),

            ("pause.photo_mode", "Modo foto"),
            ("photo.title", "Modo foto"),
            ("photo.fov", "Campo de visión"),
            ("photo.roll", "Inclinación"),
            ("photo.exposure", "Exposición"),
            ("photo.contrast", "Contraste"),
            ("photo.saturation", "Saturación"),
            ("photo.vignette", "Viñeta"),
            ("photo.depth_of_field", "Profundidad de campo"),
            ("photo.focus_distance", "Distancia de enfoque"),
            ("photo.aperture", "Apertura"),
            ("photo.time_of_day", "Hora del día"),
            ("photo.resolution", "Resolución"),
            ("photo.take", "Tomar foto"),
            ("photo.hide_panel", "Ocultar panel"),
            ("photo.open_folder", "Abrir carpeta de fotos"),
            ("photo.saved", "Foto guardada"),
            ("photo.camera_hints", "Clic derecho o stick derecho: mirar   WASD o stick izquierdo: moverse   Q/E o gatillos: bajar/subir   Espacio o A: tomar foto   Tab o Y: mostrar panel"),

            ("settings.display", "Pantalla"),
            ("settings.graphics", "Gráficos"),
            ("settings.controls", "Controles"),
            ("settings.key_bindings", "Asignación de teclas"),
            ("settings.audio", "Audio"),
            ("settings.accessibility", "Accesibilidad"),
            ("settings.language", "Idioma"),
            ("language.language", "Idioma"),
            ("language.language_info", "El idioma de los menús, los subtítulos y el texto en pantalla. Cambia en cuanto lo eliges; Confirmar lo conserva."),
            ("settings.open_logs", "Abrir carpeta de registros"),
            ("settings.unsaved_title", "¿Aplicar cambios?"),
            ("settings.unsaved_body", "Algunos ajustes de esta página cambiaron, pero no se han aplicado."),
            ("settings.apply", "Aplicar"),
            ("settings.discard", "Descartar"),
            ("settings.keep_title", "¿Conservar estos ajustes?"),
            ("settings.keep_body", "Se revertirán en {0} segundos."),
            ("settings.keep", "Conservar"),
            ("settings.revert", "Revertir"),

            ("display.window_mode", "Modo de ventana"),
            ("display.window_mode_options", "Pantalla completa,Sin bordes,Ventana"),
            ("display.resolution", "Resolución"),
            ("display.vsync", "Sincronización vertical"),
            ("display.max_frame_rate", "Fotogramas por segundo máx."),
            ("display.unlimited", "Ilimitado"),
            ("display.brightness", "Brillo"),
            ("display.ui_scale", "Escala de la interfaz"),
            ("display.color_filter", "Filtro de color"),
            ("display.color_filter_options", "Desactivado,Protanopía,Deuteranopía,Tritanopía"),
            ("display.color_filter_strength", "Intensidad del filtro"),
            ("display.reduce_flashing", "Reducir destellos y sacudidas"),

            ("graphics.texture_quality", "Calidad de texturas"),
            ("graphics.shadow_quality", "Calidad de sombras"),
            ("graphics.quality_options", "Baja,Media,Alta,Ultra"),
            ("graphics.render_scale", "Escala de renderizado"),
            ("graphics.upscaler", "Escalado"),
            ("graphics.upscaler_bilinear", "Bilineal"),
            ("graphics.upscaler_fsr1", "FSR 1"),
            ("graphics.upscaler_stp", "STP"),
            ("graphics.upscaler_fsr2", "FSR 2"),
            ("graphics.upscaler_dlss", "DLSS"),
            ("graphics.ambient_occlusion", "Oclusión ambiental"),
            ("graphics.field_of_view", "Campo de visión"),
            ("graphics.texture_quality_info", "Qué tan nítidas se ven las superficies, de cerca y a lo lejos. Los niveles más altos usan más memoria de video; si el juego se traba al girar o al entrar en zonas nuevas, baja esto primero."),
            ("graphics.texture_quality_options_info", "Texturas a un cuarto de resolución, sin filtrado anisotrópico. Para tarjetas gráficas con poca memoria de video.|Texturas a media resolución, filtrado anisotrópico 2x.|Texturas a resolución completa, filtrado anisotrópico 8x.|Texturas a resolución completa, filtrado anisotrópico 16x: pisos y paredes se mantienen nítidos incluso en ángulos pronunciados."),
            ("graphics.shadow_quality_info", "A qué distancia se dibujan las sombras y qué tan definidos son sus bordes. Las cascadas dividen esa distancia en franjas para que las sombras cercanas se vean nítidas. Uno de los ajustes más exigentes en tarjetas gráficas modestas."),
            ("graphics.shadow_quality_options_info", "Sombras hasta 25 m, una cascada, baja resolución. Bordes suaves y pixelados.|Sombras hasta 40 m, dos cascadas.|Sombras hasta 50 m, cuatro cascadas.|Sombras hasta 80 m, cuatro cascadas, mapas de sombras al doble de resolución. Bordes más nítidos, mayor costo."),
            ("graphics.render_scale_info", "La resolución a la que se renderiza el juego, como proporción de la resolución de tu pantalla; luego el escalado la amplía para llenarla. Es la mayor mejora de fotogramas por segundo disponible: al 75% solo se procesa cerca del 56% de los píxeles. Al 100% el juego se renderiza a resolución completa."),
            ("graphics.upscaler_info", "Cómo se amplía la imagen desde la escala de renderizado hasta tu pantalla. Solo se muestran los métodos que admite tu tarjeta gráfica. Al 100% no hay nada que ampliar, pero STP, FSR 2 y DLSS siguen suavizando los bordes dentados."),
            ("graphics.upscaler_bilinear_info", "Un estiramiento simple. La opción más económica, pero se ve borrosa por debajo del 100% de escala de renderizado."),
            ("graphics.upscaler_fsr1_info", "AMD FidelityFX Super Resolution 1. Amplía cada fotograma por separado y luego lo enfoca. Es económico y funciona en casi cualquier tarjeta gráfica, pero no suaviza los bordes dentados."),
            ("graphics.upscaler_stp_info", "Unity Spatial-Temporal Post-processing. Reconstruye el detalle a partir de fotogramas anteriores y suaviza los bordes dentados. Funciona en cualquier tarjeta gráfica moderna."),
            ("graphics.upscaler_fsr2_info", "AMD FidelityFX Super Resolution 2. Reconstruye el detalle a partir de fotogramas anteriores y suaviza los bordes dentados. Funciona en tarjetas gráficas AMD, NVIDIA e Intel; puede dejar estelas leves tras los movimientos rápidos."),
            ("graphics.upscaler_dlss_info", "NVIDIA Deep Learning Super Sampling. Usa IA en los núcleos Tensor de las tarjetas RTX para reconstruir el detalle a partir de fotogramas anteriores; suele dar el resultado más nítido con escalas de renderizado bajas. Solo tarjetas NVIDIA RTX."),
            ("graphics.ambient_occlusion_info", "Sombreado suave en esquinas, pliegues y donde los objetos tocan el suelo, que le da profundidad a la escena. Tiene un costo moderado para la tarjeta gráfica; desactívalo para ganar algunos fotogramas."),
            ("graphics.field_of_view_info", "Cuánto del mundo cabe en pantalla, en grados. Una vista más amplia puede reducir el mareo, sobre todo en pantallas grandes o cercanas; una más estrecha hace que lo lejano se vea más grande."),

            ("controls.mouse_sensitivity", "Sensibilidad del mouse"),
            ("controls.stick_sensitivity", "Sensibilidad del stick"),
            ("controls.invert_y", "Invertir eje Y"),
            ("controls.crouch", "Agacharse"),
            ("controls.sprint", "Correr"),
            ("controls.hold_toggle_options", "Mantener,Alternar"),
            ("controls.vibration", "Vibración"),
            ("controls.head_bob", "Balanceo de cabeza"),
            ("controls.idle_sway", "Balanceo en reposo"),

            ("audio.master", "Volumen general"),
            ("audio.music", "Música"),
            ("audio.effects", "Efectos"),
            ("audio.voice", "Voz"),
            ("audio.interface", "Interfaz"),
            ("audio.subtitles", "Subtítulos"),
            ("audio.sound_captions", "Subtítulos de sonidos"),
            ("audio.caption_size", "Tamaño de subtítulos"),
            ("audio.caption_size_options", "Pequeño,Mediano,Grande,Muy grande"),

            ("captions.speech_format", "{0}: {1}"),
            ("captions.sound_format", "[{0}]"),

            ("bindings.keyboard_mouse", "Teclado y mouse"),
            ("bindings.gamepad", "Control"),
            ("bindings.press_key", "Presiona una tecla"),
            ("bindings.press_button", "Presiona un botón"),
            ("bindings.composite_row", "{0} – {1}"),
            ("bindings.part_up", "Adelante"),
            ("bindings.part_down", "Atrás"),
            ("bindings.part_left", "Izquierda"),
            ("bindings.part_right", "Derecha"),

            ("action.Move", "Moverse"),
            ("action.Look", "Mirar"),
            ("action.Jump", "Saltar"),
            ("action.Sprint", "Correr"),
            ("action.Crouch", "Agacharse"),
            ("action.Walk", "Caminar"),
            ("action.Interact", "Interactuar"),
            ("action.Pause", "Pausa"),
            ("action.GameMenu", "Menú del juego"),
            ("action.Torch", "Linterna"),

            ("game_menu.journal", "Diario"),
            ("game_menu.map", "Mapa"),
            ("game_menu.glossary", "Glosario"),
            ("game_menu.no_journal", "Todavía no hay entradas en el diario"),
            ("game_menu.no_glossary", "Todavía no hay entradas en el glosario"),
            ("game_menu.switch_tab", "Cambiar pestaña"),
            ("journal.untitled", "Sin título"),
            ("inspect.hints", "Arrastrar o stick: girar   Rueda o gatillos: zoom   Esc o B: dejar"),
            ("inspect.found", "Encontraste: {0}. Se agregó a tu diario."),
            ("journal.select_entry", "Selecciona una entrada para leer"),
            ("map.hints", "Arrastrar o stick derecho: mover   Rueda o gatillos: zoom"),
            ("map.locations", "Lugares"),

            ("loading.continue", "Presiona cualquier botón para continuar"),
            ("startup.continue", "Presiona cualquier botón para continuar"),

            ("saves.save_title", "Guardar partida"),
            ("saves.empty", "Vacío"),
            ("saves.failed", "Error al guardar"),
            ("saves.overwrite_title", "¿Sobrescribir {0}?"),
            ("saves.overwrite_body", "Se reemplazará el guardado de esta ranura."),
            ("saves.overwrite_action", "Sobrescribir"),
            ("saves.autosave", "Guardado automático"),
            ("saves.slot", "Ranura {0}"),

            ("notify.game_saved", "Partida guardada"),
            ("notify.item_collected", "Objeto obtenido"),
            ("notify.glossary_entry", "Nueva entrada del glosario"),
            ("notify.map_location", "Mapa actualizado"),
        };

        // a table gets the list for its locale's language, so fr-FR or es-MX would get these too; a language not listed here is left to translate by hand
        static readonly (string language, (string key, string text)[] entries)[] Languages =
        {
            ("en", Entries),
            ("fr", French),
            ("es", Spanish),
        };

        static (string key, string text)[] EntriesFor(Locale locale)
        {
            string language = locale.Code.Split('-')[0];
            foreach (var (name, entries) in Languages)
            {
                if (string.Equals(name, language, System.StringComparison.OrdinalIgnoreCase)) return entries;
            }
            return null;
        }

        // for the setup page: how many of Saga's entries the project's locales lack, a missing table counting as all of them; -1 when there's nothing to check
        internal static int MissingCount()
        {
            var settings = SagaUITables.Settings();
            var collection = SagaUITables.Collection();
            if (settings == null || collection == null) return -1;
            int missing = 0;
            foreach (var locale in settings.AvailableLocales)
            {
                var entries = locale != null ? EntriesFor(locale) : null;
                if (entries == null) continue;
                var table = collection.GetTable(locale.Identifier);
                foreach (var (key, _) in entries)
                {
                    if (table == null || !HasText(table, key)) missing++;
                }
            }
            return missing;
        }

        [MenuItem("Saga/Localization/Add Missing SagaUI Strings")]
        internal static void Seed()
        {
            var settings = SagaUITables.Settings();
            var collection = SagaUITables.Collection();
            if (settings == null || collection == null)
            {
                Debug.LogError($"[SagaStringSeeder] Needs Localization settings and a resource table collection named {SagaUITables.Name}. Window > Localization > Resource Tables shows the project's collections.");
                return;
            }

            int added = 0, kept = 0;
            foreach (var locale in settings.AvailableLocales)
            {
                if (locale == null) continue;
                var entries = EntriesFor(locale);
                if (entries == null)
                {
                    Debug.LogWarning($"[SagaStringSeeder] Saga has no {locale.LocaleName} ({locale.Code}) text; its {SagaUITables.Name} table is left for you to translate.");
                    continue;
                }
                // a locale added since the last run gets its table here
                var table = collection.GetTable(locale.Identifier) ?? LocalizationEditorSettings.AddTable(collection, locale);
                if (table == null) continue;
                foreach (var (key, text) in entries)
                {
                    // an entry someone already wrote stays as written
                    if (HasText(table, key))
                    {
                        kept++;
                        continue;
                    }
                    // adds the key to the shared key list too, which gives it the id every language's table uses
                    table.AddStringEntry(key, text);
                    added++;
                }
                // edits made through the API aren't saved unless the asset is marked changed
                EditorUtility.SetDirty(table);
            }

            EditorUtility.SetDirty(collection.SharedData);
            EditorUtility.SetDirty(collection);
            AssetDatabase.SaveAssets();
            Debug.Log($"[SagaStringSeeder] Added {added} entries to {SagaUITables.Name} ({kept} already present).");
        }

        static bool HasText(ResourceTable table, string key) => table.GetEntry(key) is IStringEntry entry && !string.IsNullOrEmpty(entry.Value);
    }

    // the SagaUI collection in Unity's built-in localization (Window > Localization > Resource Tables). Saga's code and UXML still use the
    // com.unity.localization API; the upgrade wizard's redirect layer answers those calls from this collection
    internal static class SagaUITables
    {
        public const string Name = "SagaUI";

        // the project's built-in Localization settings: the registered instance, or the asset Project Settings > Localization points at
        public static LocalizationSettings Settings()
        {
            if (LocalizationSettings.Instance != null) return LocalizationSettings.Instance;
            return EditorBuildSettings.TryGetConfigObject(LocalizationSettings.ConfigName, out LocalizationSettings configured) ? configured : null;
        }

        public static ResourceTableCollection Collection()
        {
            foreach (string guid in AssetDatabase.FindAssets($"t:{nameof(ResourceTableCollection)}"))
            {
                var collection = AssetDatabase.LoadAssetAtPath<ResourceTableCollection>(AssetDatabase.GUIDToAssetPath(guid));
                if (collection != null && collection.TableCollectionName == Name) return collection;
            }
            return null;
        }

        // every locale in Project Settings > Localization has a SagaUI table
        public static bool CoverAllLocales()
        {
            var settings = Settings();
            var collection = Collection();
            if (settings == null || collection == null) return false;
            foreach (var locale in settings.AvailableLocales)
            {
                if (locale != null && collection.GetTable(locale.Identifier) == null) return false;
            }
            return true;
        }

        // after adding a locale: gives it an empty SagaUI table, filled in the Resource Tables window
        [MenuItem("Saga/Localization/Add SagaUI Tables For All Locales")]
        public static void AddMissingTables()
        {
            var settings = Settings();
            var collection = Collection();
            if (settings == null || collection == null)
            {
                Debug.LogError($"[Saga] Needs Localization settings and a {Name} collection; Project Settings > Saga lists what's missing.");
                return;
            }
            int added = 0;
            foreach (var locale in settings.AvailableLocales)
            {
                if (locale == null || collection.GetTable(locale.Identifier) != null) continue;
                if (LocalizationEditorSettings.AddTable(collection, locale) != null) added++;
            }
            EditorUtility.SetDirty(collection);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Saga] Added {added} {Name} tables; every locale now has one.");
        }
    }
}
