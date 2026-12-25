#if UNITY_EDITOR
using System.IO;
using System.Linq;
using Chubiki.UnityBridge;
using Fungus;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Chubiki.UnityEditorTools
{
    /// <summary>
    /// One-click scene setup tool: Tools -> Chubiki Setup -> Auto-Wire Menu, Intro & HUD.
    /// Safely creates any missing UI buttons/panels and binds all SerializeField references on
    /// StoryController, MainMenuController2D, HudController2D, and Player without overwriting your art/layout.
    /// </summary>
    public static class ChubikiSceneSetup
    {
        [MenuItem("Tools/Chubiki Setup/Auto-Wire Menu, Intro & HUD")]
        public static void AutoWireScene()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            GameObject? gmGo = GameObject.Find("GameManager");
            GameObject? playerGo = GameObject.Find("Player");
            GameObject? flowchartGo = GameObject.Find("Flowchart");

            if (canvasGo is null || gmGo is null || playerGo is null)
            {
                Debug.LogError("[ChubikiSetup] Не найдены обязательные объекты Canvas, GameManager или Player!");
                return;
            }

            // 1. Player: ensure BoxCollider2D + 2D Rigidbody settings
            if (playerGo.GetComponent<Collider2D>() is null)
            {
                Undo.AddComponent<BoxCollider2D>(playerGo);
            }

            var rb = playerGo.GetComponent<Rigidbody2D>();
            if (rb is not null)
            {
                Undo.RecordObject(rb, "Setup Player Rigidbody2D");
                rb.gravityScale = 0f;
                rb.freezeRotation = true;
            }

            // 2. Ensure TimerText in TopRightPanel
            Transform? topLeft = canvasGo.transform.Find("TopLeftPanel");
            Transform? topRight = canvasGo.transform.Find("TopRightPanel");
            TMP_Text? timerText = topRight?.Find("TimerText")?.GetComponent<TMP_Text>();
            if (topRight is not null && timerText is null)
            {
                timerText = CreateTmpText("TimerText", topRight, "0с", 22, new Vector2(0, -70), new Vector2(200, 36));
            }

            // 3. Wire HudController2D on Canvas
            var hud = canvasGo.GetComponent<HudController2D>() ?? Undo.AddComponent<HudController2D>(canvasGo);
            var hudSo = new SerializedObject(hud);
            SetObjRef(hudSo, "moodSlider", topRight?.Find("MoodSlider")?.GetComponent<Slider>());
            SetObjRef(hudSo, "moodLabelText", topRight?.Find("MoodLabelText")?.GetComponent<TMP_Text>());
            SetObjRef(hudSo, "timerText", timerText);
            SetObjRef(hudSo, "hintText", topLeft?.Find("HintText")?.GetComponent<TMP_Text>());
            SetObjRef(hudSo, "progressText", topLeft?.Find("ProgressText")?.GetComponent<TMP_Text>());
            SetObjRef(hudSo, "topLeftPanel", topLeft?.gameObject);
            SetObjRef(hudSo, "topRightPanel", topRight?.gameObject);
            hudSo.ApplyModifiedProperties();

            // 4. MainMenuController2D on Canvas
            var menuCtrl = canvasGo.GetComponent<MainMenuController2D>() ?? Undo.AddComponent<MainMenuController2D>(canvasGo);
            var storyCtrl = gmGo.GetComponent<StoryController>() ?? Undo.AddComponent<StoryController>(gmGo);

            Transform? mainMenuPanel = canvasGo.transform.Find("MainMenu");
            Transform? introPanel = canvasGo.transform.Find("IntroRegistrationPanel");

            // 5. Create 4 buttons inside MainMenu if missing
            if (mainMenuPanel is not null)
            {
                Button playBtn = EnsureButton("Btn_Play", mainMenuPanel, "Play", new Vector2(0, 90));
                Button rulesBtn = EnsureButton("Btn_Rules", mainMenuPanel, "Rules", new Vector2(0, 20));
                Button savesBtn = EnsureButton("Btn_Saves", mainMenuPanel, "Saves", new Vector2(0, -50));
                Button exitBtn = EnsureButton("Btn_Exit", mainMenuPanel, "Exit", new Vector2(0, -120));

                BindButton(playBtn, menuCtrl.OnPlayClicked);
                BindButton(rulesBtn, menuCtrl.OnRulesClicked);
                BindButton(savesBtn, menuCtrl.OnSavesClicked);
                BindButton(exitBtn, menuCtrl.OnExitClicked);
            }

            // 6. Create RulesPanel & SavesPanel if missing
            GameObject rulesPanel = EnsureOverlayPanel("RulesPanel", canvasGo.transform, "ПРАВИЛА ИГРЫ «ЧУБИКИ»\n\nСобери всех 4 Чубиков (Плоб, Блим, Нано, Дап) в белом пространстве.\nУправление: WASD / стрелки.\nСледи за Настроением справа сверху!");
            Button rulesBack = EnsureButton("Btn_Back", rulesPanel.transform, "Назад", new Vector2(0, -160));
            BindButton(rulesBack, menuCtrl.OnBackToMainMenuClicked);

            GameObject savesPanel = EnsureOverlayPanel("SavesPanel", canvasGo.transform, "ТАБЛИЦА РЕКОРДОВ (ТОП-5)");
            TMP_Text savesList = savesPanel.transform.Find("SavesListText")?.GetComponent<TMP_Text>()
                ?? CreateTmpText("SavesListText", savesPanel.transform, "Пока нет рекордов.", 24, new Vector2(0, 0), new Vector2(650, 260));
            Button savesBack = EnsureButton("Btn_Back", savesPanel.transform, "Назад", new Vector2(0, -160));
            BindButton(savesBack, menuCtrl.OnBackToMainMenuClicked);

            // 7. Ensure PasswordDisplayText & LoginErrorText on IntroRegistrationPanel
            TMP_Text? passwordText = null;
            TMP_Text? errorText = null;
            TMP_InputField? loginInput = null;
            TMP_Text? heroLineText = null;

            if (introPanel is not null)
            {
                loginInput = introPanel.Find("InputField (TMP)")?.GetComponent<TMP_InputField>();
                heroLineText = introPanel.Find("Text (TMP)")?.GetComponent<TMP_Text>();
                passwordText = introPanel.Find("PasswordDisplayText")?.GetComponent<TMP_Text>()
                    ?? CreateTmpText("PasswordDisplayText", introPanel, "", 28, new Vector2(0, -110), new Vector2(360, 44));
                errorText = introPanel.Find("LoginErrorText")?.GetComponent<TMP_Text>()
                    ?? CreateTmpText("LoginErrorText", introPanel, "", 20, new Vector2(0, -155), new Vector2(460, 36));
                errorText.color = new Color(0.85f, 0.15f, 0.15f, 1f);
            }

            // 8. Wire MainMenuController2D fields
            var menuSo = new SerializedObject(menuCtrl);
            SetObjRef(menuSo, "storyController", storyCtrl);
            SetObjRef(menuSo, "mainMenuPanel", mainMenuPanel?.gameObject);
            SetObjRef(menuSo, "rulesPanel", rulesPanel);
            SetObjRef(menuSo, "savesPanel", savesPanel);
            SetObjRef(menuSo, "introRegistrationPanel", introPanel?.gameObject);
            SetObjRef(menuSo, "plob", introPanel?.Find("Plob")?.GetComponent<RectTransform>());
            SetObjRef(menuSo, "blim", introPanel?.Find("Blim")?.GetComponent<RectTransform>());
            SetObjRef(menuSo, "nano", introPanel?.Find("Nano")?.GetComponent<RectTransform>());
            SetObjRef(menuSo, "dap", introPanel?.Find("Pan")?.GetComponent<RectTransform>() ?? introPanel?.Find("Dap")?.GetComponent<RectTransform>());
            SetObjRef(menuSo, "heroLineText", heroLineText);
            SetObjRef(menuSo, "savesListText", savesList);
            SetObjRef(menuSo, "loginInput", loginInput);
            SetObjRef(menuSo, "passwordDisplayText", passwordText);
            SetObjRef(menuSo, "loginErrorText", errorText);
            menuSo.ApplyModifiedProperties();

            // 9. Wire StoryController fields
            var storySo = new SerializedObject(storyCtrl);
            SetObjRef(storySo, "flowchart", flowchartGo?.GetComponent<Flowchart>());
            SetObjRef(storySo, "hud", hud);
            SetObjRef(storySo, "mainMenu", menuCtrl);
            SetObjRef(storySo, "playerMovement", playerGo.GetComponent<PlayerMovement2D>());
            storySo.ApplyModifiedProperties();

            rulesPanel.SetActive(false);
            savesPanel.SetActive(false);
            if (introPanel is not null) introPanel.gameObject.SetActive(false);
            if (mainMenuPanel is not null) mainMenuPanel.gameObject.SetActive(true);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Сцена успешно настроена и сохранена! Можно нажимать Play и тестировать MainMenu -> Intro -> Enter -> WASD.");
        }

        [MenuItem("Tools/Chubiki Setup/Setup Dialogue Box, Camera Follow & Minimap")]
        public static void SetupDialogueCameraAndMinimap()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            GameObject? playerGo = GameObject.Find("Player");
            GameObject? cameraGo = GameObject.Find("Main Camera");

            if (canvasGo == null || playerGo == null || cameraGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найдены Canvas, Player или Main Camera!");
                return;
            }

            // 1. Configure Kenney Fantasy UI Border sprite with 9-slice border
            const string kenneyBorderPath = "Assets/Art/UI/KenneyBorders/Border/panel-border-000.png";
            Sprite? borderSprite = EnsureSlicedSprite(kenneyBorderPath, new Vector4(16, 16, 16, 16));

            // 2. Create fixed bottom DialogueBoxPanel on Canvas (always at the bottom, never over RegCardImage!)
            Transform? existingBox = canvasGo.transform.Find("DialogueBoxPanel");
            GameObject dialogueBoxGo;
            if (existingBox != null)
            {
                dialogueBoxGo = existingBox.gameObject;
            }
            else
            {
                dialogueBoxGo = new GameObject("DialogueBoxPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                Undo.RegisterCreatedObjectUndo(dialogueBoxGo, "Create DialogueBoxPanel");
                dialogueBoxGo.transform.SetParent(canvasGo.transform, worldPositionStays: false);
            }

            var boxRt = dialogueBoxGo.GetComponent<RectTransform>();
            boxRt.anchorMin = new Vector2(0.08f, 0.03f);
            boxRt.anchorMax = new Vector2(0.92f, 0.24f);
            boxRt.offsetMin = Vector2.zero;
            boxRt.offsetMax = Vector2.zero;

            var boxImg = dialogueBoxGo.GetComponent<Image>();
            boxImg.color = new Color(1f, 1f, 1f, 0.96f);
            if (borderSprite != null)
            {
                boxImg.sprite = borderSprite;
                boxImg.type = Image.Type.Sliced;
            }

            TMP_Text dialogueText = dialogueBoxGo.transform.Find("DialogueText")?.GetComponent<TMP_Text>()
                ?? CreateTmpText("DialogueText", dialogueBoxGo.transform, "", 28, Vector2.zero, Vector2.zero);
            var dtRt = dialogueText.GetComponent<RectTransform>();
            dtRt.anchorMin = new Vector2(0.04f, 0.12f);
            dtRt.anchorMax = new Vector2(0.96f, 0.88f);
            dtRt.offsetMin = Vector2.zero;
            dtRt.offsetMax = Vector2.zero;
            dialogueText.alignment = TextAlignmentOptions.MidlineLeft;
            dialogueText.color = Color.black;

            // Hide old centered Text (TMP) inside IntroRegistrationPanel so it doesn't overlap RegCardImage
            Transform? oldIntroText = canvasGo.transform.Find("IntroRegistrationPanel/Text (TMP)");
            if (oldIntroText != null)
            {
                oldIntroText.gameObject.SetActive(false);
            }

            // Wire DialogueBoxPanel + DialogueText into MainMenuController2D
            var menuCtrl = canvasGo.GetComponent<MainMenuController2D>();
            if (menuCtrl != null)
            {
                var menuSo = new SerializedObject(menuCtrl);
                SetObjRef(menuSo, "dialogueBoxPanel", dialogueBoxGo);
                SetObjRef(menuSo, "heroLineText", dialogueText);
                menuSo.ApplyModifiedProperties();
            }

            dialogueBoxGo.SetActive(false);

            // 3. Attach & wire CameraFollow2D on Main Camera
            var camFollow = cameraGo.GetComponent<CameraFollow2D>() ?? Undo.AddComponent<CameraFollow2D>(cameraGo);
            var camSo = new SerializedObject(camFollow);
            SetObjRef(camSo, "target", playerGo.transform);
            camSo.ApplyModifiedProperties();

            // 4. Build Top-Left Minimap (3x3 grid of white squares + PlayerDot) inside TopLeftPanel
            Transform? topLeft = canvasGo.transform.Find("TopLeftPanel");
            if (topLeft != null)
            {
                Transform? existingMap = topLeft.Find("MinimapPanel");
                GameObject mapGo;
                if (existingMap != null)
                {
                    mapGo = existingMap.gameObject;
                }
                else
                {
                    mapGo = new GameObject("MinimapPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    Undo.RegisterCreatedObjectUndo(mapGo, "Create MinimapPanel");
                    mapGo.transform.SetParent(topLeft, worldPositionStays: false);
                }

                var mapRt = mapGo.GetComponent<RectTransform>();
                mapRt.anchorMin = new Vector2(0f, 1f);
                mapRt.anchorMax = new Vector2(0f, 1f);
                mapRt.pivot = new Vector2(0f, 1f);
                mapRt.anchoredPosition = new Vector2(12f, -110f);
                mapRt.sizeDelta = new Vector2(138f, 138f);

                var mapBg = mapGo.GetComponent<Image>();
                mapBg.color = new Color(0.18f, 0.20f, 0.24f, 0.85f);

                Transform? gridTr = mapGo.transform.Find("GridCells");
                GameObject gridGo;
                if (gridTr != null)
                {
                    gridGo = gridTr.gameObject;
                }
                else
                {
                    gridGo = new GameObject("GridCells", typeof(RectTransform), typeof(GridLayoutGroup));
                    Undo.RegisterCreatedObjectUndo(gridGo, "Create GridCells");
                    gridGo.transform.SetParent(mapGo.transform, worldPositionStays: false);
                }

                var gridRt = gridGo.GetComponent<RectTransform>();
                gridRt.anchorMin = Vector2.zero;
                gridRt.anchorMax = Vector2.one;
                gridRt.offsetMin = new Vector2(6f, 6f);
                gridRt.offsetMax = new Vector2(-6f, -6f);

                var gridLayout = gridGo.GetComponent<GridLayoutGroup>();
                gridLayout.cellSize = new Vector2(39f, 39f);
                gridLayout.spacing = new Vector2(4f, 4f);
                gridLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
                gridLayout.constraintCount = 3;

                while (gridGo.transform.childCount < 9)
                {
                    var cell = new GameObject($"Cell_{gridGo.transform.childCount}", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    Undo.RegisterCreatedObjectUndo(cell, "Create Minimap Cell");
                    cell.transform.SetParent(gridGo.transform, worldPositionStays: false);
                    cell.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.92f);
                }

                Transform? dotTr = mapGo.transform.Find("PlayerDot");
                GameObject dotGo;
                if (dotTr != null)
                {
                    dotGo = dotTr.gameObject;
                }
                else
                {
                    dotGo = new GameObject("PlayerDot", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                    Undo.RegisterCreatedObjectUndo(dotGo, "Create PlayerDot");
                    dotGo.transform.SetParent(mapGo.transform, worldPositionStays: false);
                }

                var dotRt = dotGo.GetComponent<RectTransform>();
                dotRt.anchorMin = new Vector2(0.5f, 0.5f);
                dotRt.anchorMax = new Vector2(0.5f, 0.5f);
                dotRt.sizeDelta = new Vector2(12f, 12f);
                dotGo.GetComponent<Image>().color = new Color(0.08f, 0.65f, 0.95f, 1f);

                var minimapCtrl = mapGo.GetComponent<MinimapController2D>() ?? Undo.AddComponent<MinimapController2D>(mapGo);
                var mmSo = new SerializedObject(minimapCtrl);
                SetObjRef(mmSo, "playerTransform", playerGo.transform);
                SetObjRef(mmSo, "mapArea", mapRt);
                SetObjRef(mmSo, "playerDot", dotRt);
                mmSo.ApplyModifiedProperties();
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Готово: нижнее DialogueBoxPanel (Kenney Border), CameraFollow2D на Main Camera и мини-карта (3x3 белых квадрата) слева сверху!");
        }

        [MenuItem("Tools/Chubiki Setup/Apply Full UI, Minimap & 4 NPCs Update")]
        public static void ApplyFullSceneUpdate()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            GameObject? playerGo = GameObject.Find("Player");
            GameObject? cameraGo = GameObject.Find("Main Camera");
            GameObject? gmGo = GameObject.Find("GameManager");

            if (canvasGo == null || playerGo == null || cameraGo == null || gmGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найдены Canvas, Player, Main Camera или GameManager!");
                return;
            }

            var storyCtrl = gmGo.GetComponent<StoryController>();

            // 1. CanvasScaler (Scale With Screen Size 1920x1080)
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            if (scaler != null)
            {
                Undo.RecordObject(scaler, "Configure CanvasScaler");
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
                scaler.matchWidthOrHeight = 0.5f;
            }

            // 2. Smooth Player Rigidbody2D + CameraFollow2D
            var rb = playerGo.GetComponent<Rigidbody2D>();
            if (rb != null)
            {
                Undo.RecordObject(rb, "Smooth Player Rigidbody2D");
                rb.gravityScale = 0f;
                rb.freezeRotation = true;
                rb.interpolation = RigidbodyInterpolation2D.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            }

            var camFollow = cameraGo.GetComponent<CameraFollow2D>() ?? Undo.AddComponent<CameraFollow2D>(cameraGo);
            var camSo = new SerializedObject(camFollow);
            SetObjRef(camSo, "target", playerGo.transform);
            camSo.ApplyModifiedProperties();

            // 3. Redistribute UI assets:
            //    - Large Double Kenney Panel for DialogueBoxPanel
            //    - Previous DialogueBox sprite (panel-border-000.png) as MinimapPanel frame!
            Sprite? largeDialogueSprite = EnsureSlicedSprite(
                "Assets/Art/UI/KenneyBorders/Double/Border/panel-border-015.png",
                new Vector4(32, 32, 32, 32))
                ?? EnsureSlicedSprite(
                "Assets/Art/UI/KenneyBorders/Double/Panel/panel-000.png",
                new Vector4(32, 32, 32, 32));

            Sprite? minimapFrameSprite = EnsureSlicedSprite(
                "Assets/Art/UI/KenneyBorders/Border/panel-border-000.png",
                new Vector4(16, 16, 16, 16));

            // 4. Big bottom DialogueBoxPanel (with speaker, body, hint, and 2 choice buttons)
            Transform? boxTr = canvasGo.transform.Find("DialogueBoxPanel");
            GameObject boxGo = boxTr != null
                ? boxTr.gameObject
                : new GameObject("DialogueBoxPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            if (boxTr == null)
            {
                Undo.RegisterCreatedObjectUndo(boxGo, "Create DialogueBoxPanel");
                boxGo.transform.SetParent(canvasGo.transform, worldPositionStays: false);
            }

            var boxRt = boxGo.GetComponent<RectTransform>();
            boxRt.anchorMin = new Vector2(0.06f, 0.03f);
            boxRt.anchorMax = new Vector2(0.94f, 0.29f);
            boxRt.offsetMin = Vector2.zero;
            boxRt.offsetMax = Vector2.zero;

            var boxImg = boxGo.GetComponent<Image>();
            boxImg.color = new Color(0.98f, 0.98f, 1f, 0.97f);
            if (largeDialogueSprite != null)
            {
                boxImg.sprite = largeDialogueSprite;
                boxImg.type = Image.Type.Sliced;
                boxImg.pixelsPerUnitMultiplier = 0.65f;
            }

            TMP_Text speakerText = boxGo.transform.Find("SpeakerNameText")?.GetComponent<TMP_Text>()
                ?? CreateTmpText("SpeakerNameText", boxGo.transform, "", 30, Vector2.zero, Vector2.zero);
            SetAnchoredRect(speakerText.GetComponent<RectTransform>(), new Vector2(0.04f, 0.74f), new Vector2(0.55f, 0.94f));
            speakerText.alignment = TextAlignmentOptions.MidlineLeft;
            speakerText.fontStyle = FontStyles.Bold;
            speakerText.color = new Color(0.10f, 0.22f, 0.45f, 1f);

            TMP_Text bodyText = boxGo.transform.Find("DialogueText")?.GetComponent<TMP_Text>()
                ?? CreateTmpText("DialogueText", boxGo.transform, "", 28, Vector2.zero, Vector2.zero);
            SetAnchoredRect(bodyText.GetComponent<RectTransform>(), new Vector2(0.04f, 0.24f), new Vector2(0.96f, 0.74f));
            bodyText.alignment = TextAlignmentOptions.TopLeft;
            bodyText.color = Color.black;

            TMP_Text nextHint = boxGo.transform.Find("DialogueNextHintText")?.GetComponent<TMP_Text>()
                ?? CreateTmpText("DialogueNextHintText", boxGo.transform, "[E / Пробел] Далее", 20, Vector2.zero, Vector2.zero);
            SetAnchoredRect(nextHint.GetComponent<RectTransform>(), new Vector2(0.60f, 0.05f), new Vector2(0.96f, 0.22f));
            nextHint.alignment = TextAlignmentOptions.MidlineRight;
            nextHint.color = new Color(0.35f, 0.38f, 0.45f, 1f);

            Button choice0 = EnsureButton("ChoiceBtn_0", boxGo.transform, "Вариант 1", new Vector2(-210, -78));
            Button choice1 = EnsureButton("ChoiceBtn_1", boxGo.transform, "Вариант 2", new Vector2(210, -78));
            choice0.GetComponent<RectTransform>().sizeDelta = new Vector2(390, 44);
            choice1.GetComponent<RectTransform>().sizeDelta = new Vector2(390, 44);
            choice0.gameObject.SetActive(false);
            choice1.gameObject.SetActive(false);

            if (storyCtrl != null)
            {
                var storySo = new SerializedObject(storyCtrl);
                SetObjRef(storySo, "dialogueBoxPanel", boxGo);
                SetObjRef(storySo, "dialogueSpeakerText", speakerText);
                SetObjRef(storySo, "dialogueBodyText", bodyText);
                SetObjRef(storySo, "dialogueNextHintText", nextHint);
                SetObjRef(storySo, "choiceButton0", choice0);
                SetObjRef(storySo, "choiceButton0Text", choice0.GetComponentInChildren<TMP_Text>());
                SetObjRef(storySo, "choiceButton1", choice1);
                SetObjRef(storySo, "choiceButton1Text", choice1.GetComponentInChildren<TMP_Text>());
                storySo.ApplyModifiedProperties();
            }

            boxGo.SetActive(false);

            // 5. Shift auto-password (PasswordDisplayText) slightly to the RIGHT relative to Login input
            Transform? introPanel = canvasGo.transform.Find("IntroRegistrationPanel");
            if (introPanel != null)
            {
                RectTransform? loginRt = introPanel.Find("InputField (TMP)")?.GetComponent<RectTransform>();
                RectTransform? passRt = introPanel.Find("PasswordDisplayText")?.GetComponent<RectTransform>();
                if (passRt != null)
                {
                    Undo.RecordObject(passRt, "Shift PasswordDisplayText Right");
                    float targetX = loginRt != null ? loginRt.anchoredPosition.x + 85f : 85f;
                    float targetY = loginRt != null ? loginRt.anchoredPosition.y - 68f : -110f;
                    passRt.anchoredPosition = new Vector2(targetX, targetY);
                    var passTmp = passRt.GetComponent<TMP_Text>();
                    if (passTmp != null)
                    {
                        passTmp.alignment = TextAlignmentOptions.MidlineLeft;
                    }
                }
            }

            // 6. Place 4 Chubik NPCs at exact requested positions + RegistrationSpots
            GameObject regRoot = GameObject.Find("RegistrationSpots") ?? new GameObject("RegistrationSpots");
            GameObject npcRoot = GameObject.Find("ChubiksWorld") ?? new GameObject("ChubiksWorld");

            // Blue = bottom-left, Yellow = top, Orange = right, Pink = top-right (between yellow and orange)
            Transform plobNpc = EnsureWorldNpc(npcRoot.transform, regRoot.transform, storyCtrl,
                objName: "Plob_NPC", chubikId: "Plob", displayName: "Плоб",
                questTitle: "Найти бабочку для Плоба",
                worldPos: new Vector3(-15f, -12f, 0f), regPos: new Vector3(-2.5f, 1.5f, 0f),
                spritePath: "Assets/Art/Sprites/sadplob.png", fallbackColor: new Color(0.2f, 0.45f, 0.95f));

            Transform nanoNpc = EnsureWorldNpc(npcRoot.transform, regRoot.transform, storyCtrl,
                objName: "Nano_NPC", chubikId: "Nano", displayName: "Нано",
                questTitle: "Проводить Нано к компании",
                worldPos: new Vector3(0f, 15f, 0f), regPos: new Vector3(0.8f, 1.5f, 0f),
                spritePath: "Assets/Art/Sprites/sadnano.png", fallbackColor: new Color(0.98f, 0.85f, 0.15f));

            Transform dapNpc = EnsureWorldNpc(npcRoot.transform, regRoot.transform, storyCtrl,
                objName: "Dap_NPC", chubikId: "Dap", displayName: "Дап",
                questTitle: "Пройти холмы вместе с Дапом",
                worldPos: new Vector3(15f, 0f, 0f), regPos: new Vector3(2.5f, 1.5f, 0f),
                spritePath: "Assets/Art/Sprites/saddap.png", fallbackColor: new Color(1f, 0.55f, 0.12f));

            Transform blimNpc = EnsureWorldNpc(npcRoot.transform, regRoot.transform, storyCtrl,
                objName: "Blim_NPC", chubikId: "Blim", displayName: "Блим",
                questTitle: "Уделить внимание Блиму сквозь хмурю",
                worldPos: new Vector3(12f, 12f, 0f), regPos: new Vector3(-0.8f, 1.5f, 0f),
                spritePath: "Assets/Art/Sprites/sadblim.png", fallbackColor: new Color(0.95f, 0.35f, 0.68f));

            // 7. Rebuild MinimapPanel as ONE single unified square with previous dialogue border + 4 colored NPC dots
            Transform? topLeft = canvasGo.transform.Find("TopLeftPanel");
            if (topLeft != null)
            {
                Transform? mapTr = topLeft.Find("MinimapPanel");
                GameObject mapGo = mapTr != null
                    ? mapTr.gameObject
                    : new GameObject("MinimapPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                if (mapTr == null)
                {
                    Undo.RegisterCreatedObjectUndo(mapGo, "Create MinimapPanel");
                    mapGo.transform.SetParent(topLeft, worldPositionStays: false);
                }

                // Remove old 3x3 GridCells tile grid!
                Transform? oldGrid = mapGo.transform.Find("GridCells");
                if (oldGrid != null)
                {
                    Undo.DestroyObjectImmediate(oldGrid.gameObject);
                }

                var mapRt = mapGo.GetComponent<RectTransform>();
                mapRt.anchorMin = new Vector2(0f, 1f);
                mapRt.anchorMax = new Vector2(0f, 1f);
                mapRt.pivot = new Vector2(0f, 1f);
                mapRt.anchoredPosition = new Vector2(14f, -110f);
                mapRt.sizeDelta = new Vector2(160f, 160f);

                var mapImg = mapGo.GetComponent<Image>();
                mapImg.color = new Color(1f, 1f, 1f, 0.96f);
                if (minimapFrameSprite != null)
                {
                    mapImg.sprite = minimapFrameSprite;
                    mapImg.type = Image.Type.Sliced;
                }

                RectTransform playerDot = EnsureMinimapDot(mapGo.transform, "PlayerDot", new Color(0.05f, 0.15f, 0.25f, 1f), 12f);
                RectTransform plobDot = EnsureMinimapDot(mapGo.transform, "PlobDot", new Color(0.18f, 0.45f, 0.98f, 1f), 10f);
                RectTransform nanoDot = EnsureMinimapDot(mapGo.transform, "NanoDot", new Color(0.98f, 0.82f, 0.10f, 1f), 10f);
                RectTransform dapDot = EnsureMinimapDot(mapGo.transform, "DapDot", new Color(1f, 0.52f, 0.10f, 1f), 10f);
                RectTransform blimDot = EnsureMinimapDot(mapGo.transform, "BlimDot", new Color(0.95f, 0.35f, 0.68f, 1f), 10f);

                // Keep PlayerDot rendered on top of NPC dots
                playerDot.SetAsLastSibling();

                var minimapCtrl = mapGo.GetComponent<MinimapController2D>() ?? Undo.AddComponent<MinimapController2D>(mapGo);
                var mmSo = new SerializedObject(minimapCtrl);
                SetObjRef(mmSo, "playerTransform", playerGo.transform);
                SetObjRef(mmSo, "mapArea", mapRt);
                SetObjRef(mmSo, "playerDot", playerDot);
                SetObjRef(mmSo, "plobWorld", plobNpc);
                SetObjRef(mmSo, "nanoWorld", nanoNpc);
                SetObjRef(mmSo, "dapWorld", dapNpc);
                SetObjRef(mmSo, "blimWorld", blimNpc);
                SetObjRef(mmSo, "plobDot", plobDot);
                SetObjRef(mmSo, "nanoDot", nanoDot);
                SetObjRef(mmSo, "dapDot", dapDot);
                SetObjRef(mmSo, "blimDot", blimDot);
                mmSo.ApplyModifiedProperties();
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Полное обновление применено: большое диалоговое окно (Double Border), единый квадрат мини-карты с 4 цветными маркерами NPC, авто-пароль сдвинут правее, плавный Player/Camera и 4 NPC с квестами!");
        }

        [MenuItem("Tools/Chubiki Setup/Polish NPCs, Solid Colliders, Pink HUD & TopLeft Minimap")]
        public static void PolishScenePass()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            GameObject? playerGo = GameObject.Find("Player");
            GameObject? gmGo = GameObject.Find("GameManager");

            if (canvasGo == null || playerGo == null || gmGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найдены Canvas, Player или GameManager!");
                return;
            }

            // 1. Ensure Player has a solid BoxCollider2D so physical collisions & triggers work 100%
            var playerCol = playerGo.GetComponent<BoxCollider2D>();
            if (playerCol == null) playerCol = Undo.AddComponent<BoxCollider2D>(playerGo);
            playerCol.isTrigger = false;

            var playerRb = playerGo.GetComponent<Rigidbody2D>();
            if (playerRb != null)
            {
                playerRb.bodyType = RigidbodyType2D.Dynamic;
                playerRb.gravityScale = 0f;
                playerRb.freezeRotation = true;
                playerRb.interpolation = RigidbodyInterpolation2D.Interpolate;
            }

            // 2. Resize 4 NPCs to match Player (~0.115-0.135), move Orange closer to right edge,
            //    and give each NPC a SOLID BoxCollider2D (isTrigger=false) + Kinematic Rigidbody2D + Trigger CircleCollider2D
            GameObject? npcRoot = GameObject.Find("ChubiksWorld");
            if (npcRoot != null)
            {
                ConfigureSolidNpc(npcRoot.transform.Find("Plob_NPC"), playerGo.transform, scale: 0.135f, newPos: null);
                ConfigureSolidNpc(npcRoot.transform.Find("Nano_NPC"), playerGo.transform, scale: 0.115f, newPos: null);
                ConfigureSolidNpc(npcRoot.transform.Find("Dap_NPC"),  playerGo.transform, scale: 0.115f, newPos: new Vector3(20.5f, 0f, 0f));
                ConfigureSolidNpc(npcRoot.transform.Find("Blim_NPC"), playerGo.transform, scale: 0.115f, newPos: null);
            }

            // 3. Pink color for HUD hints & counters matching the background aesthetic
            Color hudPink = new Color(0.91f, 0.36f, 0.62f, 1f);
            SetTmpColor(canvasGo.transform.Find("TopLeftPanel/HintText"), hudPink);
            SetTmpColor(canvasGo.transform.Find("TopLeftPanel/ProgressText"), hudPink);
            SetTmpColor(canvasGo.transform.Find("TopRightPanel/MoodLabelText"), hudPink);
            SetTmpColor(canvasGo.transform.Find("TopRightPanel/TimerText"), hudPink);

            // 4. Move MinimapPanel to the exact Top-Left corner of Canvas so it NEVER overlaps HintText / ProgressText
            Transform? topLeft = canvasGo.transform.Find("TopLeftPanel");
            Transform? mapTr = canvasGo.transform.Find("MinimapPanel") ?? topLeft?.Find("MinimapPanel");
            if (mapTr != null)
            {
                mapTr.SetParent(canvasGo.transform, worldPositionStays: false);
                var mapRt = mapTr.GetComponent<RectTransform>();
                mapRt.anchorMin = new Vector2(0f, 1f);
                mapRt.anchorMax = new Vector2(0f, 1f);
                mapRt.pivot = new Vector2(0f, 1f);
                mapRt.anchoredPosition = new Vector2(20f, -20f);
                mapRt.sizeDelta = new Vector2(155f, 155f);

                // Place TopLeftPanel (ProgressText + HintText) cleanly to the right of MinimapPanel
                if (topLeft != null)
                {
                    var tlRt = topLeft.GetComponent<RectTransform>();
                    tlRt.anchorMin = new Vector2(0f, 1f);
                    tlRt.anchorMax = new Vector2(0f, 1f);
                    tlRt.pivot = new Vector2(0f, 1f);
                    tlRt.anchoredPosition = new Vector2(195f, -20f);
                    tlRt.sizeDelta = new Vector2(460f, 140f);
                }

                // Bind minimapPanel to HudController2D so it hides during MainMenu / Intro
                var hud = canvasGo.GetComponent<HudController2D>();
                if (hud != null)
                {
                    var hudSo = new SerializedObject(hud);
                    SetObjRef(hudSo, "minimapPanel", mapTr.gameObject);
                    hudSo.ApplyModifiedProperties();
                }
            }

            // 5. Shift PasswordDisplayText slightly LOWER (keeping rightward alignment)
            Transform? introPanel = canvasGo.transform.Find("IntroRegistrationPanel");
            if (introPanel != null)
            {
                RectTransform? loginRt = introPanel.Find("InputField (TMP)")?.GetComponent<RectTransform>();
                RectTransform? passRt = introPanel.Find("PasswordDisplayText")?.GetComponent<RectTransform>();
                if (passRt != null)
                {
                    Undo.RecordObject(passRt, "Move PasswordDisplayText Lower");
                    float x = loginRt != null ? loginRt.anchoredPosition.x + 85f : passRt.anchoredPosition.x;
                    float y = loginRt != null ? loginRt.anchoredPosition.y - 115f : passRt.anchoredPosition.y - 48f;
                    passRt.anchoredPosition = new Vector2(x, y);
                }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Готово: Player BoxCollider2D + [E] починены, 4 NPC осязаемы и размером с игрока, оранжевый у правого края, розовый HUD-текст, мини-карта в левом верхнем углу и авто-пароль ниже!");
        }

        private static void ConfigureSolidNpc(Transform? npcTr, Transform playerTransform, float scale, Vector3? newPos)
        {
            if (npcTr == null)
            {
                return;
            }

            GameObject go = npcTr.gameObject;
            Undo.RecordObject(npcTr, $"Polish {go.name}");
            npcTr.localScale = new Vector3(scale, scale, 1f);
            if (newPos.HasValue)
            {
                npcTr.position = newPos.Value;
            }

            // Kinematic Rigidbody2D so the NPC is a solid immovable obstacle
            var rb = go.GetComponent<Rigidbody2D>();
            if (rb == null) rb = Undo.AddComponent<Rigidbody2D>(go);
            rb.bodyType = RigidbodyType2D.Kinematic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;

            // 1) Solid body BoxCollider2D (isTrigger = false) -> Player cannot walk through/under NPC!
            var solidCol = go.GetComponent<BoxCollider2D>();
            if (solidCol == null) solidCol = Undo.AddComponent<BoxCollider2D>(go);
            solidCol.isTrigger = false;

            // 2) Outer interaction CircleCollider2D (isTrigger = true) -> "[E] Поговорить"
            var triggerCol = go.GetComponent<CircleCollider2D>();
            if (triggerCol == null) triggerCol = Undo.AddComponent<CircleCollider2D>(go);
            triggerCol.isTrigger = true;
            triggerCol.radius = 16f; // at scale ~0.12 -> ~1.9 world units interaction radius

            var npc = go.GetComponent<ChubikNPC2D>();
            if (npc != null)
            {
                var so = new SerializedObject(npc);
                SetObjRef(so, "playerTransform", playerTransform);
                SetObjRef(so, "solidBodyCollider", solidCol);
                so.FindProperty("interactDistance").floatValue = 2.6f;
                so.ApplyModifiedProperties();
            }
        }

        private static void SetTmpColor(Transform? tr, Color color)
        {
            if (tr == null) return;
            var tmp = tr.GetComponent<TMP_Text>();
            if (tmp != null)
            {
                Undo.RecordObject(tmp, $"Color {tr.name}");
                tmp.color = color;
            }
        }

        [MenuItem("Tools/Chubiki Setup/Setup Pause & Victory Menus")]
        public static void SetupPauseAndVictoryMenus()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            if (canvasGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найден объект Canvas!");
                return;
            }

            var menuCtrl = canvasGo.GetComponent<MainMenuController2D>();
            if (menuCtrl == null)
            {
                Debug.LogError("[ChubikiSetup] На Canvas не найден компонент MainMenuController2D!");
                return;
            }

            Color hudPink = new Color(0.91f, 0.36f, 0.62f, 1f);

            // 1. Re-bind SavesPanel/Btn_Back to OnBackClicked so it returns to MainMenu, PauseMenu, or VictoryPanel
            Transform? savesBackTr = canvasGo.transform.Find("SavesPanel/Btn_Back");
            Button? savesBackBtn = savesBackTr != null ? savesBackTr.GetComponent<Button>() : null;
            if (savesBackBtn != null)
            {
                BindButton(savesBackBtn, menuCtrl.OnBackClicked);
            }

            // 2. Create/update PauseMenuPanel
            GameObject pausePanel = EnsureOverlayPanel("PauseMenuPanel", canvasGo.transform, "ПАУЗА");
            Transform? pauseTitleTr = pausePanel.transform.Find("TitleText");
            if (pauseTitleTr != null)
            {
                var pauseTitleRt = pauseTitleTr.GetComponent<RectTransform>();
                pauseTitleRt.anchoredPosition = new Vector2(0f, 160f);
                pauseTitleRt.sizeDelta = new Vector2(600f, 80f);
                var pauseTitleTmp = pauseTitleTr.GetComponent<TMP_Text>();
                if (pauseTitleTmp != null)
                {
                    pauseTitleTmp.fontSize = 38f;
                    pauseTitleTmp.fontStyle = FontStyles.Bold;
                    pauseTitleTmp.color = hudPink;
                }
            }

            Button resumeBtn = EnsureButton("Btn_Resume", pausePanel.transform, "Продолжить", new Vector2(0f, 60f));
            Button pauseSavesBtn = EnsureButton("Btn_Saves", pausePanel.transform, "Saves", new Vector2(0f, -10f));
            Button pauseMenuBtn = EnsureButton("Btn_MainMenu", pausePanel.transform, "В главное меню", new Vector2(0f, -80f));
            Button pauseQuitBtn = EnsureButton("Btn_Quit", pausePanel.transform, "Quit", new Vector2(0f, -150f));

            BindButton(resumeBtn, menuCtrl.OnResumeClicked);
            BindButton(pauseSavesBtn, menuCtrl.OnSavesClicked);
            BindButton(pauseMenuBtn, menuCtrl.OnBackToMainMenuClicked);
            BindButton(pauseQuitBtn, menuCtrl.OnExitClicked);

            // 3. Create/update VictoryPanel
            GameObject victoryPanel = EnsureOverlayPanel("VictoryPanel", canvasGo.transform, "ВСЕ ЧУБИКИ СОБРАНЫ!");
            Sprite? victoryBorder = EnsureSlicedSprite(
                "Assets/Art/UI/KenneyBorders/Double/Border/panel-border-015.png",
                new Vector4(32f, 32f, 32f, 32f));
            var victoryImg = victoryPanel.GetComponent<Image>();
            if (victoryImg != null && victoryBorder != null)
            {
                victoryImg.sprite = victoryBorder;
                victoryImg.type = Image.Type.Sliced;
            }

            Transform? victoryTitleTr = victoryPanel.transform.Find("TitleText");
            if (victoryTitleTr != null)
            {
                var victoryTitleRt = victoryTitleTr.GetComponent<RectTransform>();
                victoryTitleRt.anchoredPosition = new Vector2(0f, 160f);
                victoryTitleRt.sizeDelta = new Vector2(760f, 90f);
                var victoryTitleTmp = victoryTitleTr.GetComponent<TMP_Text>();
                if (victoryTitleTmp != null)
                {
                    victoryTitleTmp.fontSize = 36f;
                    victoryTitleTmp.fontStyle = FontStyles.Bold;
                    victoryTitleTmp.color = hudPink;
                }
            }

            Transform? existingStatsTr = victoryPanel.transform.Find("VictoryStatsText");
            TMP_Text victoryStatsTmp = existingStatsTr != null && existingStatsTr.GetComponent<TMP_Text>() != null
                ? existingStatsTr.GetComponent<TMP_Text>()
                : CreateTmpText("VictoryStatsText", victoryPanel.transform, "Время прохождения: 00:00", 28f, new Vector2(0f, 15f), new Vector2(720f, 180f));

            var statsRt = victoryStatsTmp.GetComponent<RectTransform>();
            statsRt.anchoredPosition = new Vector2(0f, 15f);
            statsRt.sizeDelta = new Vector2(720f, 180f);
            victoryStatsTmp.fontSize = 28f;
            victoryStatsTmp.color = new Color(0.15f, 0.16f, 0.22f, 1f);

            Button victorySavesBtn = EnsureButton("Btn_Saves", victoryPanel.transform, "Saves", new Vector2(-240f, -140f));
            Button victoryMenuBtn = EnsureButton("Btn_MainMenu", victoryPanel.transform, "В главное меню", new Vector2(0f, -140f));
            Button victoryQuitBtn = EnsureButton("Btn_Quit", victoryPanel.transform, "Quit", new Vector2(240f, -140f));

            BindButton(victorySavesBtn, menuCtrl.OnSavesClicked);
            BindButton(victoryMenuBtn, menuCtrl.OnBackToMainMenuClicked);
            BindButton(victoryQuitBtn, menuCtrl.OnExitClicked);

            // 4. Wire PauseMenuPanel, VictoryPanel, and VictoryStatsText onto MainMenuController2D
            var menuSo = new SerializedObject(menuCtrl);
            SetObjRef(menuSo, "pauseMenuPanel", pausePanel);
            SetObjRef(menuSo, "victoryPanel", victoryPanel);
            SetObjRef(menuSo, "victoryStatsText", victoryStatsTmp);
            menuSo.ApplyModifiedProperties();

            pausePanel.SetActive(false);
            victoryPanel.SetActive(false);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Меню паузы (Esc) и экран завершения (время, Saves, В главное меню, Quit) настроены и сохранены!");
        }

        [MenuItem("Tools/Chubiki Setup/Setup Difficulty & Defeat Panels")]
        public static void SetupDifficultyAndDefeatPanels()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            if (canvasGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найден объект Canvas!");
                return;
            }

            var menuCtrl = canvasGo.GetComponent<MainMenuController2D>();
            if (menuCtrl == null)
            {
                Debug.LogError("[ChubikiSetup] На Canvas не найден компонент MainMenuController2D!");
                return;
            }

            Color hudPink = new Color(0.91f, 0.36f, 0.62f, 1f);

            // 1. DifficultySelectPanel
            GameObject diffPanel = EnsureOverlayPanel("DifficultySelectPanel", canvasGo.transform, "ВЫБЕРИ СЛОЖНОСТЬ");
            Transform? diffTitleTr = diffPanel.transform.Find("TitleText");
            if (diffTitleTr != null)
            {
                var diffTitleRt = diffTitleTr.GetComponent<RectTransform>();
                diffTitleRt.anchoredPosition = new Vector2(0f, 175f);
                diffTitleRt.sizeDelta = new Vector2(720f, 80f);
                var diffTitleTmp = diffTitleTr.GetComponent<TMP_Text>();
                if (diffTitleTmp != null)
                {
                    diffTitleTmp.fontSize = 36f;
                    diffTitleTmp.fontStyle = FontStyles.Bold;
                    diffTitleTmp.color = hudPink;
                }
            }

            Button easyBtn = EnsureWideButton("Btn_Easy", diffPanel.transform, "Easy", new Vector2(0f, 70f));
            Button medBtn = EnsureWideButton("Btn_Medium", diffPanel.transform, "Medium", new Vector2(0f, -5f));
            Button hardBtn = EnsureWideButton("Btn_Hard", diffPanel.transform, "Hard", new Vector2(0f, -80f));
            Button diffBackBtn = EnsureButton("Btn_Back", diffPanel.transform, "Назад", new Vector2(0f, -165f));

            BindButton(easyBtn, menuCtrl.OnSelectEasyClicked);
            BindButton(medBtn, menuCtrl.OnSelectMediumClicked);
            BindButton(hardBtn, menuCtrl.OnSelectHardClicked);
            BindButton(diffBackBtn, menuCtrl.OnBackToMainMenuClicked);

            // 2. DefeatPanel
            GameObject defeatPanel = EnsureOverlayPanel("DefeatPanel", canvasGo.transform, "ПРОИГРЫШ");
            Transform? defeatTitleTr = defeatPanel.transform.Find("TitleText");
            if (defeatTitleTr != null)
            {
                var defeatTitleRt = defeatTitleTr.GetComponent<RectTransform>();
                defeatTitleRt.anchoredPosition = new Vector2(0f, 150f);
                defeatTitleRt.sizeDelta = new Vector2(720f, 80f);
                var defeatTitleTmp = defeatTitleTr.GetComponent<TMP_Text>();
                if (defeatTitleTmp != null)
                {
                    defeatTitleTmp.fontSize = 38f;
                    defeatTitleTmp.fontStyle = FontStyles.Bold;
                    defeatTitleTmp.color = new Color(0.85f, 0.22f, 0.42f, 1f);
                }
            }

            Transform? existingReasonTr = defeatPanel.transform.Find("DefeatReasonText");
            TMP_Text defeatReasonTmp = existingReasonTr != null && existingReasonTr.GetComponent<TMP_Text>() != null
                ? existingReasonTr.GetComponent<TMP_Text>()
                : CreateTmpText("DefeatReasonText", defeatPanel.transform, "Ты обидел всех Чубиков, они больше не вернутся.", 28f, new Vector2(0f, 20f), new Vector2(760f, 140f));

            var reasonRt = defeatReasonTmp.GetComponent<RectTransform>();
            reasonRt.anchoredPosition = new Vector2(0f, 20f);
            reasonRt.sizeDelta = new Vector2(760f, 140f);
            defeatReasonTmp.fontSize = 28f;
            defeatReasonTmp.color = new Color(0.15f, 0.16f, 0.22f, 1f);

            Button defeatMenuBtn = EnsureButton("Btn_MainMenu", defeatPanel.transform, "В главное меню", new Vector2(-140f, -130f));
            Button defeatQuitBtn = EnsureButton("Btn_Quit", defeatPanel.transform, "Quit", new Vector2(140f, -130f));

            BindButton(defeatMenuBtn, menuCtrl.OnBackToMainMenuClicked);
            BindButton(defeatQuitBtn, menuCtrl.OnExitClicked);

            // 3. Wire DifficultySelectPanel, DefeatPanel, and DefeatReasonText onto MainMenuController2D
            var menuSo = new SerializedObject(menuCtrl);
            SetObjRef(menuSo, "difficultySelectPanel", diffPanel);
            SetObjRef(menuSo, "defeatPanel", defeatPanel);
            SetObjRef(menuSo, "defeatReasonText", defeatReasonTmp);
            menuSo.ApplyModifiedProperties();

            diffPanel.SetActive(false);
            defeatPanel.SetActive(false);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Панель выбора сложности (Easy/Medium/Hard) и экран поражения настроены и сохранены!");
        }

        [MenuItem("Tools/Chubiki Setup/Setup Butterfly & 4 Playable Challenges")]
        public static void SetupButterflyAndChallenges()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            GameObject? gmGo = GameObject.Find("GameManager");
            GameObject? playerGo = GameObject.Find("Player");

            if (canvasGo == null || gmGo == null || playerGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найдены Canvas, GameManager или Player!");
                return;
            }

            var storyCtrl = gmGo.GetComponent<StoryController>();
            GameObject? npcRoot = GameObject.Find("ChubiksWorld");
            if (npcRoot == null)
            {
                npcRoot = new GameObject("ChubiksWorld");
                Undo.RegisterCreatedObjectUndo(npcRoot, "Create ChubiksWorld");
            }

            // 1. Place ButterflyItem at (9, -16, 0) — right side, lower than Plob (-15, -12)
            Transform? existingButterfly = npcRoot.transform.Find("ButterflyItem");
            GameObject butterflyGo = existingButterfly != null
                ? existingButterfly.gameObject
                : new GameObject("ButterflyItem", typeof(SpriteRenderer), typeof(CircleCollider2D), typeof(ButterflyPickup2D));
            if (existingButterfly == null)
            {
                Undo.RegisterCreatedObjectUndo(butterflyGo, "Create ButterflyItem");
                butterflyGo.transform.SetParent(npcRoot.transform, worldPositionStays: false);
            }

            butterflyGo.transform.position = new Vector3(9f, -16f, 0f);
            butterflyGo.transform.localScale = new Vector3(0.09f, 0.09f, 1f);

            var bfSr = butterflyGo.GetComponent<SpriteRenderer>();
            if (bfSr != null)
            {
                Sprite? bfSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Sprites/Butterfly.png");
                if (bfSprite != null)
                {
                    bfSr.sprite = bfSprite;
                    bfSr.color = Color.white;
                }
                bfSr.sortingOrder = 6;
            }

            var bfCol = butterflyGo.GetComponent<CircleCollider2D>();
            if (bfCol != null)
            {
                bfCol.isTrigger = true;
                bfCol.radius = 12f;
            }

            var butterflyComp = butterflyGo.GetComponent<ButterflyPickup2D>();
            if (butterflyComp == null) butterflyComp = Undo.AddComponent<ButterflyPickup2D>(butterflyGo);
            var bfSo = new SerializedObject(butterflyComp);
            SetObjRef(bfSo, "playerTransform", playerGo.transform);
            SetObjRef(bfSo, "storyController", storyCtrl);
            bfSo.ApplyModifiedProperties();

            // 2. Add ButterflyDot on MinimapPanel and wire to MinimapController2D
            Transform? mapTr = canvasGo.transform.Find("MinimapPanel") ?? canvasGo.transform.Find("TopLeftPanel/MinimapPanel");
            if (mapTr != null)
            {
                RectTransform bfDot = EnsureMinimapDot(mapTr, "ButterflyDot", new Color(0.133f, 0.827f, 0.933f, 1f), 12f);
                Transform? playerDotTr = mapTr.Find("PlayerDot");
                if (playerDotTr != null) playerDotTr.SetAsLastSibling();

                var minimapCtrl = mapTr.GetComponent<MinimapController2D>();
                if (minimapCtrl != null)
                {
                    var mmSo = new SerializedObject(minimapCtrl);
                    SetObjRef(mmSo, "butterflyWorld", butterflyGo.transform);
                    SetObjRef(mmSo, "butterflyDot", bfDot);
                    mmSo.ApplyModifiedProperties();
                }
            }

            // 3. Ensure ChubikChallenge2D on GameManager and wire placeholder arrows + NPCs
            var challengeCtrl = gmGo.GetComponent<ChubikChallenge2D>();
            if (challengeCtrl == null) challengeCtrl = Undo.AddComponent<ChubikChallenge2D>(gmGo);

            ChubikNPC2D? plobNpc = npcRoot.transform.Find("Plob_NPC")?.GetComponent<ChubikNPC2D>();
            ChubikNPC2D? blimNpc = npcRoot.transform.Find("Blim_NPC")?.GetComponent<ChubikNPC2D>();
            ChubikNPC2D? nanoNpc = npcRoot.transform.Find("Nano_NPC")?.GetComponent<ChubikNPC2D>();
            ChubikNPC2D? dapNpc = npcRoot.transform.Find("Dap_NPC")?.GetComponent<ChubikNPC2D>();

            var chSo = new SerializedObject(challengeCtrl);
            SetObjRef(chSo, "arrowLeftSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Sprites/left.png"));
            SetObjRef(chSo, "arrowRightSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Sprites/right.png"));
            SetObjRef(chSo, "arrowUpSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Sprites/top.png"));
            SetObjRef(chSo, "arrowDownSprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Sprites/floor.png"));
            SetObjRef(chSo, "plobCopySprite", AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Sprites/PlobMain.png"));
            SetObjRef(chSo, "hillSprite", LoadFirstSpriteAtPath("Assets/Art/Sprites/holms.png"));
            SetObjRef(chSo, "storyController", storyCtrl);
            SetObjRef(chSo, "playerTransform", playerGo.transform);
            SetObjRef(chSo, "plobNpc", plobNpc);
            SetObjRef(chSo, "blimNpc", blimNpc);
            SetObjRef(chSo, "nanoNpc", nanoNpc);
            SetObjRef(chSo, "dapNpc", dapNpc);
            chSo.ApplyModifiedProperties();

            // 4. Wire challengeController on all 4 NPCs and butterflyItem on Plob_NPC
            WireNpcChallenge(plobNpc, challengeCtrl, butterflyComp);
            WireNpcChallenge(blimNpc, challengeCtrl, null);
            WireNpcChallenge(nanoNpc, challengeCtrl, null);
            WireNpcChallenge(dapNpc, challengeCtrl, null);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Бабочка (9, -16) и все 4 игровых испытания (стрелки-заглушки left/right/top/floor) настроены и сохранены!");
        }

        private static void WireNpcChallenge(ChubikNPC2D? npc, ChubikChallenge2D challengeCtrl, ButterflyPickup2D? butterfly)
        {
            if (npc == null) return;
            var so = new SerializedObject(npc);
            SetObjRef(so, "challengeController", challengeCtrl);
            if (butterfly != null) SetObjRef(so, "butterflyItem", butterfly);
            so.ApplyModifiedProperties();
        }

        [MenuItem("Tools/Chubiki Setup/Polish UI, Gradient Mood Bar, Choices & Victory Huddle")]
        public static void PolishUiMoodBarAndEnding()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            if (canvasGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найден объект Canvas!");
                return;
            }

            // 1. Generate rectangular horizontal gradient sprite for Mood Bar
            const string gradientAssetPath = "Assets/Art/UI/MoodBarGradient.png";
            Directory.CreateDirectory("Assets/Art/UI");
            Sprite? gradientSprite = CreateGradientBarSprite(gradientAssetPath);

            // 2. Rectangular gradient MoodSlider + wider TopRightPanel
            Transform? topRight = canvasGo.transform.Find("TopRightPanel");
            if (topRight != null)
            {
                var trRt = topRight.GetComponent<RectTransform>();
                if (trRt != null)
                {
                    Undo.RecordObject(trRt, "Widen TopRightPanel");
                    trRt.anchorMin = new Vector2(1f, 1f);
                    trRt.anchorMax = new Vector2(1f, 1f);
                    trRt.pivot = new Vector2(1f, 1f);
                    trRt.anchoredPosition = new Vector2(-20f, -20f);
                    trRt.sizeDelta = new Vector2(360f, 145f);
                }

                Transform? sliderTr = topRight.Find("MoodSlider");
                if (sliderTr != null)
                {
                    var sliderRt = sliderTr.GetComponent<RectTransform>();
                    if (sliderRt != null)
                    {
                        Undo.RecordObject(sliderRt, "Style Rectangular MoodSlider");
                        sliderRt.anchorMin = new Vector2(1f, 1f);
                        sliderRt.anchorMax = new Vector2(1f, 1f);
                        sliderRt.pivot = new Vector2(1f, 1f);
                        sliderRt.anchoredPosition = new Vector2(-10f, -14f);
                        sliderRt.sizeDelta = new Vector2(280f, 26f);
                    }

                    var slider = sliderTr.GetComponent<Slider>();
                    if (slider != null)
                    {
                        Undo.RecordObject(slider, "Disable MoodSlider Interactable");
                        slider.interactable = false;
                    }

                    Transform? bgTr = sliderTr.Find("Background");
                    if (bgTr != null)
                    {
                        var bgRt = bgTr.GetComponent<RectTransform>();
                        if (bgRt != null) SetAnchoredRect(bgRt, Vector2.zero, Vector2.one);
                        var bgImg = bgTr.GetComponent<Image>();
                        if (bgImg != null)
                        {
                            Undo.RecordObject(bgImg, "Rectangular MoodSlider Background");
                            bgImg.sprite = null;
                            bgImg.color = new Color(0.90f, 0.84f, 0.88f, 1f);
                        }
                    }

                    Transform? fillAreaTr = sliderTr.Find("Fill Area");
                    if (fillAreaTr != null)
                    {
                        var faRt = fillAreaTr.GetComponent<RectTransform>();
                        if (faRt != null)
                        {
                            faRt.anchorMin = Vector2.zero;
                            faRt.anchorMax = Vector2.one;
                            faRt.offsetMin = new Vector2(2f, 2f);
                            faRt.offsetMax = new Vector2(-2f, -2f);
                        }

                        Transform? fillTr = fillAreaTr.Find("Fill");
                        if (fillTr != null)
                        {
                            var fRt = fillTr.GetComponent<RectTransform>();
                            if (fRt != null) SetAnchoredRect(fRt, Vector2.zero, Vector2.one);
                            var fImg = fillTr.GetComponent<Image>();
                            if (fImg != null)
                            {
                                Undo.RecordObject(fImg, "Gradient MoodSlider Fill");
                                fImg.sprite = gradientSprite;
                                fImg.type = Image.Type.Simple;
                                fImg.color = Color.white;
                            }
                        }
                    }

                    Transform? handleAreaTr = sliderTr.Find("Handle Slide Area");
                    if (handleAreaTr != null)
                    {
                        handleAreaTr.gameObject.SetActive(false);
                    }
                }

                ConfigureTopCornerLabel(
                    topRight.Find("MoodLabelText"),
                    new Vector2(1f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(-10f, -48f),
                    new Vector2(340f, 38f),
                    22f,
                    TextAlignmentOptions.MidlineRight);

                ConfigureTopCornerLabel(
                    topRight.Find("TimerText"),
                    new Vector2(1f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(-10f, -88f),
                    new Vector2(340f, 34f),
                    20f,
                    TextAlignmentOptions.MidlineRight);
            }

            // 3. Widen TopLeftPanel texts (ProgressText & HintText)
            Transform? topLeft = canvasGo.transform.Find("TopLeftPanel");
            if (topLeft != null)
            {
                var tlRt = topLeft.GetComponent<RectTransform>();
                if (tlRt != null)
                {
                    Undo.RecordObject(tlRt, "Widen TopLeftPanel");
                    tlRt.anchorMin = new Vector2(0f, 1f);
                    tlRt.anchorMax = new Vector2(0f, 1f);
                    tlRt.pivot = new Vector2(0f, 1f);
                    tlRt.anchoredPosition = new Vector2(195f, -20f);
                    tlRt.sizeDelta = new Vector2(780f, 155f);
                }

                ConfigureTopCornerLabel(
                    topLeft.Find("ProgressText"),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 0f),
                    new Vector2(740f, 42f),
                    26f,
                    TextAlignmentOptions.TopLeft);

                ConfigureTopCornerLabel(
                    topLeft.Find("HintText"),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(0f, -46f),
                    new Vector2(760f, 100f),
                    22f,
                    TextAlignmentOptions.TopLeft);
            }

            // 4. Stretch DialogueBoxPanel & full-width stacked Choice buttons
            Transform? boxTr = canvasGo.transform.Find("DialogueBoxPanel");
            if (boxTr != null)
            {
                var boxRt = boxTr.GetComponent<RectTransform>();
                if (boxRt != null) SetAnchoredRect(boxRt, new Vector2(0.05f, 0.02f), new Vector2(0.95f, 0.32f));

                Transform? spTr = boxTr.Find("SpeakerNameText");
                if (spTr != null)
                {
                    SetAnchoredRect(spTr.GetComponent<RectTransform>(), new Vector2(0.03f, 0.78f), new Vector2(0.55f, 0.95f));
                    var spTmp = spTr.GetComponent<TMP_Text>();
                    if (spTmp != null)
                    {
                        spTmp.fontSize = 28f;
                        spTmp.fontStyle = FontStyles.Bold;
                        spTmp.alignment = TextAlignmentOptions.MidlineLeft;
                    }
                }

                Transform? bodyTr = boxTr.Find("DialogueText");
                if (bodyTr != null)
                {
                    SetAnchoredRect(bodyTr.GetComponent<RectTransform>(), new Vector2(0.03f, 0.46f), new Vector2(0.97f, 0.77f));
                    var bodyTmp = bodyTr.GetComponent<TMP_Text>();
                    if (bodyTmp != null)
                    {
                        bodyTmp.fontSize = 25f;
                        bodyTmp.alignment = TextAlignmentOptions.TopLeft;
                        bodyTmp.textWrappingMode = TextWrappingModes.Normal;
                    }
                }

                Transform? hintTr = boxTr.Find("DialogueNextHintText");
                if (hintTr != null)
                {
                    SetAnchoredRect(hintTr.GetComponent<RectTransform>(), new Vector2(0.60f, 0.80f), new Vector2(0.97f, 0.95f));
                    var hintTmp = hintTr.GetComponent<TMP_Text>();
                    if (hintTmp != null)
                    {
                        hintTmp.fontSize = 19f;
                        hintTmp.alignment = TextAlignmentOptions.MidlineRight;
                    }
                }

                StretchDialogueChoice(boxTr.Find("ChoiceBtn_0"), new Vector2(0.03f, 0.24f), new Vector2(0.97f, 0.42f));
                StretchDialogueChoice(boxTr.Find("ChoiceBtn_1"), new Vector2(0.03f, 0.04f), new Vector2(0.97f, 0.22f));
            }

            // 5. Update serialized MainMenuController2D scatter offsets (Nano UP, Dap DOWN)
            var menuCtrl = canvasGo.GetComponent<MainMenuController2D>();
            if (menuCtrl != null)
            {
                var menuSo = new SerializedObject(menuCtrl);
                SerializedProperty? nanoOff = menuSo.FindProperty("nanoScatterOffset");
                if (nanoOff != null) nanoOff.vector2Value = new Vector2(0f, 950f);
                SerializedProperty? dapOff = menuSo.FindProperty("dapScatterOffset");
                if (dapOff != null) dapOff.vector2Value = new Vector2(0f, -950f);
                menuSo.ApplyModifiedProperties();
            }

            // 6. Cozy Chubik huddle at the end (World RegistrationSpots + VictoryPanel UI group)
            Transform? regRoot = GameObject.Find("RegistrationSpots")?.transform;
            if (regRoot != null)
            {
                MoveSpot(regRoot.Find("Spot_Plob"), new Vector3(-1.60f, 0.15f, 0f));
                MoveSpot(regRoot.Find("Spot_Blim"), new Vector3(-0.55f, 0.40f, 0f));
                MoveSpot(regRoot.Find("Spot_Nano"), new Vector3(0.55f, 0.40f, 0f));
                MoveSpot(regRoot.Find("Spot_Dap"),  new Vector3(1.60f, 0.15f, 0f));
            }

            Transform? victoryTr = canvasGo.transform.Find("VictoryPanel");
            if (victoryTr != null)
            {
                Transform? vTitle = victoryTr.Find("TitleText");
                if (vTitle != null)
                {
                    var rt = vTitle.GetComponent<RectTransform>();
                    rt.anchoredPosition = new Vector2(0f, 220f);
                }

                Transform? vStats = victoryTr.Find("VictoryStatsText");
                if (vStats != null)
                {
                    var rt = vStats.GetComponent<RectTransform>();
                    rt.anchoredPosition = new Vector2(0f, -25f);
                    rt.sizeDelta = new Vector2(760f, 150f);
                }

                MoveAnchoredY(victoryTr.Find("Btn_Saves"), -185f);
                MoveAnchoredY(victoryTr.Find("Btn_MainMenu"), -185f);
                MoveAnchoredY(victoryTr.Find("Btn_Quit"), -185f);

                Transform? huddleTr = victoryTr.Find("VictoryChubiksGroup");
                GameObject huddleGo = huddleTr != null
                    ? huddleTr.gameObject
                    : new GameObject("VictoryChubiksGroup", typeof(RectTransform));
                if (huddleTr == null)
                {
                    Undo.RegisterCreatedObjectUndo(huddleGo, "Create VictoryChubiksGroup");
                    huddleGo.transform.SetParent(victoryTr, worldPositionStays: false);
                }

                var hRt = huddleGo.GetComponent<RectTransform>();
                hRt.anchorMin = new Vector2(0.5f, 0.5f);
                hRt.anchorMax = new Vector2(0.5f, 0.5f);
                hRt.pivot = new Vector2(0.5f, 0.5f);
                hRt.anchoredPosition = new Vector2(0f, 105f);
                hRt.sizeDelta = new Vector2(520f, 130f);

                EnsureHuddleImage(huddleGo.transform, "Plob", "Assets/Art/Sprites/PlobMain.png", new Vector2(-150f, 0f));
                EnsureHuddleImage(huddleGo.transform, "Blim", "Assets/Art/Sprites/BlimMain.png", new Vector2(-50f, 6f));
                EnsureHuddleImage(huddleGo.transform, "Nano", "Assets/Art/Sprites/NanoMain.png", new Vector2(50f, 6f));
                EnsureHuddleImage(huddleGo.transform, "Dap",  "Assets/Art/Sprites/PanMain.png",  new Vector2(150f, 0f));
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Готово: прямоугольный градиентный MoodSlider, широкие тексты/ответы, Нано вверх / Дап вниз, и кучка из 4 Чубиков в финале!");
        }

        private static Sprite? CreateGradientBarSprite(string assetPath)
        {
            const int width = 256;
            const int height = 32;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false);

            Color pink = new Color(0.925f, 0.365f, 0.545f, 1f);   // Блим (розовый)
            Color blue = new Color(0.357f, 0.431f, 0.961f, 1f);   // Плоб (синий)
            Color yellow = new Color(1.000f, 0.808f, 0.149f, 1f); // Нано (жёлтый)
            Color orange = new Color(0.953f, 0.478f, 0.125f, 1f); // Дап (оранжевый)

            for (int x = 0; x < width; x++)
            {
                float t = x / (float)(width - 1);
                Color c = t < 1f / 3f
                    ? Color.Lerp(pink, blue, t * 3f)
                    : t < 2f / 3f
                        ? Color.Lerp(blue, yellow, (t - 1f / 3f) * 3f)
                        : Color.Lerp(yellow, orange, (t - 2f / 3f) * 3f);

                for (int y = 0; y < height; y++)
                {
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        /// <summary>
        /// Генерирует чёткий 512x512 RGBA 9-slice спрайт прямоугольника со сглаженными углами (SDF),
        /// чтобы диалоговое окно не мылилось и не растягивалось в пиксели (вместо 96x96 1-bit ассета).
        /// </summary>
        private static Sprite? CreateCrispRoundedRectSprite(string assetPath, bool borderOnly)
        {
            const int size = 512;
            const float radius = 26f;
            const float borderThickness = 7f;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false);
            var pixels = new Color32[size * size];

            float half = size * 0.5f;
            Vector2 innerHalf = new(half - radius - 2f, half - radius - 2f);

            for (int y = 0; y < size; y++)
            {
                int row = y * size;
                float py = Mathf.Abs(y + 0.5f - half) - innerHalf.y;
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - half) - innerHalf.x;
                    float dx = Mathf.Max(px, 0f);
                    float dy = Mathf.Max(py, 0f);
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) + Mathf.Min(Mathf.Max(px, py), 0f) - radius;

                    float alpha = Mathf.Clamp01(0.5f - dist);
                    if (borderOnly)
                    {
                        float innerAlpha = Mathf.Clamp01(0.5f - (dist + borderThickness));
                        alpha = Mathf.Clamp01(alpha - innerAlpha);
                    }

                    byte a = (byte)Mathf.RoundToInt(alpha * 255f);
                    pixels[row + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(assetPath) ?? "Assets/Art/UI");
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100f;
                importer.spriteBorder = new Vector4(64f, 64f, 64f, 64f);
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static void ConfigureTopCornerLabel(
            Transform? tr,
            Vector2 anchor,
            Vector2 pivot,
            Vector2 pos,
            Vector2 size,
            float fontSize,
            TextAlignmentOptions align)
        {
            if (tr == null) return;
            var rt = tr.GetComponent<RectTransform>();
            if (rt != null)
            {
                Undo.RecordObject(rt, $"Layout {tr.name}");
                rt.anchorMin = anchor;
                rt.anchorMax = anchor;
                rt.pivot = pivot;
                rt.anchoredPosition = pos;
                rt.sizeDelta = size;
            }

            var tmp = tr.GetComponent<TMP_Text>();
            if (tmp != null)
            {
                Undo.RecordObject(tmp, $"Style {tr.name}");
                tmp.fontSize = fontSize;
                tmp.alignment = align;
                tmp.textWrappingMode = TextWrappingModes.Normal;
            }
        }

        private static void StretchDialogueChoice(Transform? btnTr, Vector2 anchorMin, Vector2 anchorMax)
        {
            if (btnTr == null) return;
            var rt = btnTr.GetComponent<RectTransform>();
            if (rt != null) SetAnchoredRect(rt, anchorMin, anchorMax);

            Transform? labelTr = btnTr.Find("Label");
            if (labelTr != null)
            {
                var lrt = labelTr.GetComponent<RectTransform>();
                if (lrt != null) SetAnchoredRect(lrt, new Vector2(0.02f, 0.05f), new Vector2(0.98f, 0.95f));
                var tmp = labelTr.GetComponent<TMP_Text>();
                if (tmp != null)
                {
                    tmp.fontSize = 22f;
                    tmp.alignment = TextAlignmentOptions.MidlineLeft;
                    tmp.textWrappingMode = TextWrappingModes.Normal;
                }
            }
        }

        private static void MoveSpot(Transform? spotTr, Vector3 pos)
        {
            if (spotTr == null) return;
            Undo.RecordObject(spotTr, $"Move {spotTr.name}");
            spotTr.position = pos;
        }

        private static void MoveAnchoredY(Transform? tr, float y)
        {
            if (tr == null) return;
            var rt = tr.GetComponent<RectTransform>();
            if (rt != null)
            {
                Undo.RecordObject(rt, $"Move {tr.name}");
                rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
            }
        }

        private static void EnsureHuddleImage(Transform parent, string name, string spritePath, Vector2 pos)
        {
            Transform? existing = parent.Find(name);
            GameObject go = existing != null
                ? existing.gameObject
                : new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            if (existing == null)
            {
                Undo.RegisterCreatedObjectUndo(go, $"Create Victory Huddle {name}");
                go.transform.SetParent(parent, worldPositionStays: false);
            }

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(115f, 115f);

            var img = go.GetComponent<Image>();
            img.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            img.preserveAspect = true;
            img.color = Color.white;
        }

        private static Button EnsureWideButton(string name, Transform parent, string label, Vector2 anchoredPos)
        {
            Button btn = EnsureButton(name, parent, label, anchoredPos);
            var rt = btn.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(480f, 56f);
            var tmp = btn.GetComponentInChildren<TMP_Text>();
            if (tmp != null)
            {
                tmp.text = label;
                tmp.fontSize = 24f;
                var lrt = tmp.GetComponent<RectTransform>();
                lrt.sizeDelta = new Vector2(440f, 44f);
            }
            return btn;
        }

        private static void SetAnchoredRect(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static RectTransform EnsureMinimapDot(Transform parent, string name, Color color, float size)
        {
            Transform? existing = parent.Find(name);
            GameObject go = existing != null
                ? existing.gameObject
                : new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            if (existing == null)
            {
                Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
                go.transform.SetParent(parent, worldPositionStays: false);
            }

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size);
            go.GetComponent<Image>().color = color;
            return rt;
        }

        private static Transform EnsureWorldNpc(
            Transform npcParent,
            Transform regParent,
            StoryController? storyCtrl,
            string objName,
            string chubikId,
            string displayName,
            string questTitle,
            Vector3 worldPos,
            Vector3 regPos,
            string spritePath,
            Color fallbackColor)
        {
            Transform? spotTr = regParent.Find($"Spot_{chubikId}");
            GameObject spotGo = spotTr != null ? spotTr.gameObject : new GameObject($"Spot_{chubikId}");
            if (spotTr == null)
            {
                Undo.RegisterCreatedObjectUndo(spotGo, $"Create Spot_{chubikId}");
                spotGo.transform.SetParent(regParent, worldPositionStays: false);
            }

            spotGo.transform.position = regPos;

            Transform? existing = npcParent.Find(objName);
            GameObject go = existing != null
                ? existing.gameObject
                : new GameObject(objName, typeof(SpriteRenderer), typeof(CircleCollider2D), typeof(ChubikNPC2D));
            if (existing == null)
            {
                Undo.RegisterCreatedObjectUndo(go, $"Create {objName}");
                go.transform.SetParent(npcParent, worldPositionStays: false);
            }

            go.transform.position = worldPos;
            go.transform.localScale = new Vector3(0.35f, 0.35f, 1f);

            var sr = go.GetComponent<SpriteRenderer>();
            Sprite? sp = LoadFirstSpriteAtPath(spritePath);
            if (sp != null)
            {
                sr.sprite = sp;
                sr.color = Color.white;
            }
            else
            {
                sr.color = fallbackColor;
            }

            var col = go.GetComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 5.5f;

            var npc = go.GetComponent<ChubikNPC2D>();
            var npcSo = new SerializedObject(npc);
            npcSo.FindProperty("chubikId").stringValue = chubikId;
            npcSo.FindProperty("displayName").stringValue = displayName;
            npcSo.FindProperty("questTitle").stringValue = questTitle;
            SetObjRef(npcSo, "storyController", storyCtrl);
            SetObjRef(npcSo, "registrationSpot", spotGo.transform);
            npcSo.ApplyModifiedProperties();

            return go.transform;
        }

        private static Sprite? EnsureSlicedSprite(string assetPath, Vector4 border)
        {
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                bool dirty = false;
                if (importer.textureType != TextureImporterType.Sprite)
                {
                    importer.textureType = TextureImporterType.Sprite;
                    dirty = true;
                }

                if (importer.spriteBorder != border)
                {
                    importer.spriteBorder = border;
                    dirty = true;
                }

                if (dirty)
                {
                    importer.SaveAndReimport();
                }
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        [MenuItem("Tools/Chubiki Setup/Apply Latest UI & Intro Polish")]
        public static void ApplyLatestUiAndIntroPolish()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            if (canvasGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найден объект Canvas!");
                return;
            }

            var menuCtrl = canvasGo.GetComponent<MainMenuController2D>();
            Color hudPink = new Color(0.91f, 0.36f, 0.62f, 1f);

            // 1. Shorten difficulty button labels to Easy / Medium / Hard
            Transform? diffPanel = canvasGo.transform.Find("DifficultySelectPanel");
            if (diffPanel != null)
            {
                SetButtonLabelAndSize(diffPanel.Find("Btn_Easy"), "Easy", new Vector2(280f, 56f));
                SetButtonLabelAndSize(diffPanel.Find("Btn_Medium"), "Medium", new Vector2(280f, 56f));
                SetButtonLabelAndSize(diffPanel.Find("Btn_Hard"), "Hard", new Vector2(280f, 56f));
            }

            // 2. Move PasswordDisplayText up ~1 cm (+38 px) and add Skip Intro button
            Transform? introPanel = canvasGo.transform.Find("IntroRegistrationPanel");
            if (introPanel != null)
            {
                RectTransform? loginRt = introPanel.Find("InputField (TMP)")?.GetComponent<RectTransform>();
                RectTransform? passRt = introPanel.Find("PasswordDisplayText")?.GetComponent<RectTransform>();
                if (passRt != null)
                {
                    Undo.RecordObject(passRt, "Move PasswordDisplayText Up ~1cm");
                    float targetY = loginRt != null ? loginRt.anchoredPosition.y - 77f : -20f;
                    passRt.anchoredPosition = new Vector2(passRt.anchoredPosition.x, targetY);
                }

                Button skipBtn = EnsureButton("Btn_SkipIntro", introPanel, "Пропустить [Space]", new Vector2(-28f, -28f));
                var skipRt = skipBtn.GetComponent<RectTransform>();
                if (skipRt != null)
                {
                    Undo.RecordObject(skipRt, "Anchor Skip Intro Button Top-Right");
                    skipRt.anchorMin = new Vector2(1f, 1f);
                    skipRt.anchorMax = new Vector2(1f, 1f);
                    skipRt.pivot = new Vector2(1f, 1f);
                    skipRt.anchoredPosition = new Vector2(-28f, -28f);
                    skipRt.sizeDelta = new Vector2(250f, 46f);
                }

                var skipImg = skipBtn.GetComponent<Image>();
                if (skipImg != null)
                {
                    Undo.RecordObject(skipImg, "Style Skip Intro Button");
                    skipImg.color = new Color(1f, 0.96f, 0.98f, 0.95f);
                }

                TMP_Text? skipLabel = skipBtn.GetComponentInChildren<TMP_Text>(true);
                if (skipLabel != null)
                {
                    Undo.RecordObject(skipLabel, "Style Skip Intro Label");
                    skipLabel.text = "Пропустить [Space]";
                    skipLabel.fontSize = 20f;
                    skipLabel.color = hudPink;
                    var labelRt = skipLabel.GetComponent<RectTransform>();
                    if (labelRt != null) SetAnchoredRect(labelRt, Vector2.zero, Vector2.one);
                }

                if (menuCtrl != null)
                {
                    BindButton(skipBtn, menuCtrl.OnSkipIntroClicked);
                    var menuSo = new SerializedObject(menuCtrl);
                    SetObjRef(menuSo, "skipIntroButton", skipBtn);
                    menuSo.ApplyModifiedProperties();
                }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Кнопки Easy/Medium/Hard, позиция авто-пароля и кнопка пропуска интро применены и сохранены!");
        }

        private static void SetButtonLabelAndSize(Transform? btnTr, string text, Vector2 size)
        {
            if (btnTr == null)
            {
                return;
            }

            var rt = btnTr.GetComponent<RectTransform>();
            if (rt != null)
            {
                Undo.RecordObject(rt, $"Resize {btnTr.name}");
                rt.sizeDelta = size;
            }

            TMP_Text? label = btnTr.GetComponentInChildren<TMP_Text>(true);
            if (label != null)
            {
                Undo.RecordObject(label, $"Rename {btnTr.name} Label");
                label.text = text;
                var labelRt = label.GetComponent<RectTransform>();
                if (labelRt != null)
                {
                    labelRt.sizeDelta = new Vector2(size.x - 20f, size.y - 8f);
                }
            }
        }

        [MenuItem("Tools/Chubiki Setup/Setup Registration Podium & Dap Flowers")]
        public static void SetupRegistrationPodiumAndDapFlowers()
        {
            // 1. Generate clean rounded gray podium sprite matching MainMenu.png style
            const string podiumAssetPath = "Assets/Art/UI/RegistrationPodium.png";
            Directory.CreateDirectory("Assets/Art/UI");
            Sprite? podiumSprite = CreateRegistrationPodiumSprite(podiumAssetPath);

            // 2. Move RegistrationSpots beside ButterflyItem (9, -16) -> (4.5, -16.5, 0)
            GameObject? regRoot = GameObject.Find("RegistrationSpots");
            if (regRoot == null)
            {
                regRoot = new GameObject("RegistrationSpots");
                Undo.RegisterCreatedObjectUndo(regRoot, "Create RegistrationSpots");
            }

            Undo.RecordObject(regRoot.transform, "Move RegistrationSpots Beside Butterfly");
            regRoot.transform.position = new Vector3(4.5f, -16.5f, 0f);
            regRoot.transform.localScale = Vector3.one;

            // Podium visual child behind the Chubiks
            Transform? podiumTr = regRoot.transform.Find("RegistrationPodium");
            GameObject podiumGo = podiumTr != null
                ? podiumTr.gameObject
                : new GameObject("RegistrationPodium", typeof(SpriteRenderer));
            if (podiumTr == null)
            {
                Undo.RegisterCreatedObjectUndo(podiumGo, "Create RegistrationPodium");
                podiumGo.transform.SetParent(regRoot.transform, worldPositionStays: false);
            }

            podiumGo.transform.localPosition = new Vector3(0f, -0.30f, 0f);
            podiumGo.transform.localScale = new Vector3(1.18f, 1.05f, 1f);
            var podiumSr = podiumGo.GetComponent<SpriteRenderer>();
            if (podiumSr != null)
            {
                podiumSr.sprite = podiumSprite;
                podiumSr.color = Color.white;
                podiumSr.sortingOrder = -2;
            }

            // Arrange the 4 return spots in the cozy MainMenu / Intro huddle on top of the podium
            EnsureLocalSpot(regRoot.transform, "Spot_Dap",  new Vector3(-1.55f, -0.15f, 0f));
            EnsureLocalSpot(regRoot.transform, "Spot_Plob", new Vector3(-0.45f,  0.35f, 0f));
            EnsureLocalSpot(regRoot.transform, "Spot_Blim", new Vector3( 0.65f,  0.10f, 0f));
            EnsureLocalSpot(regRoot.transform, "Spot_Nano", new Vector3( 1.65f, -0.10f, 0f));

            // Move Player and Main Camera right in front of the Registration Podium (beside Butterfly)
            GameObject? playerGo = GameObject.Find("Player");
            if (playerGo != null)
            {
                Undo.RecordObject(playerGo.transform, "Move Player to Registration Podium");
                playerGo.transform.position = new Vector3(4.5f, -13.5f, 0f);
            }

            GameObject? camGo = GameObject.Find("Main Camera");
            if (camGo != null)
            {
                Undo.RecordObject(camGo.transform, "Move Main Camera to Registration Podium");
                camGo.transform.position = new Vector3(4.5f, -13.5f, -10f);
            }

            // 3. Plant flower meadow around Dap_NPC using all 5 sprites
            GameObject? chubiksWorld = GameObject.Find("ChubiksWorld");
            if (chubiksWorld == null)
            {
                chubiksWorld = new GameObject("ChubiksWorld");
                Undo.RegisterCreatedObjectUndo(chubiksWorld, "Create ChubiksWorld");
            }

            Transform? dapTr = chubiksWorld.transform.Find("Dap_NPC");
            Vector3 dapCenter = dapTr != null ? dapTr.position : new Vector3(20.5f, 0f, 0f);

            Transform? existingMeadow = chubiksWorld.transform.Find("DapFlowerMeadow");
            GameObject meadowGo = existingMeadow != null
                ? existingMeadow.gameObject
                : new GameObject("DapFlowerMeadow");
            if (existingMeadow == null)
            {
                Undo.RegisterCreatedObjectUndo(meadowGo, "Create DapFlowerMeadow");
                meadowGo.transform.SetParent(chubiksWorld.transform, worldPositionStays: false);
            }

            // Clear previous flowers so re-running stays clean & idempotent
            for (int i = meadowGo.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(meadowGo.transform.GetChild(i).gameObject);
            }

            Sprite? cyan   = LoadFirstSpriteAtPath("Assets/Art/Sprites/cyanflower.png");
            Sprite? red    = LoadFirstSpriteAtPath("Assets/Art/Sprites/redflower.png");
            Sprite? pink   = LoadFirstSpriteAtPath("Assets/Art/Sprites/pinkflower.png");
            Sprite? sun    = LoadFirstSpriteAtPath("Assets/Art/Sprites/sunflower.png");
            Sprite? violet = LoadFirstSpriteAtPath("Assets/Art/Sprites/violet.png");

            (string Name, Sprite? Sprite, Vector2 Offset, float Scale)[] flowers =
            {
                ("Flower_Sunflower_1", sun,    new Vector2(-2.2f,  1.8f), 0.17f),
                ("Flower_Cyan_1",      cyan,   new Vector2(-3.1f,  0.2f), 0.16f),
                ("Flower_Pink_1",      pink,   new Vector2(-2.0f, -1.7f), 0.18f),
                ("Flower_Red_1",       red,    new Vector2(-0.6f,  2.3f), 0.16f),
                ("Flower_Violet_1",    violet, new Vector2( 0.8f,  2.0f), 0.15f),
                ("Flower_Cyan_2",      cyan,   new Vector2( 1.2f, -1.9f), 0.16f),
                ("Flower_Sunflower_2", sun,    new Vector2(-0.4f, -2.4f), 0.15f),
                ("Flower_Pink_2",      pink,   new Vector2( 1.4f,  0.8f), 0.15f),
                ("Flower_Red_2",       red,    new Vector2(-4.0f,  1.9f), 0.15f),
                ("Flower_Violet_2",    violet, new Vector2(-3.9f, -1.6f), 0.16f),
                ("Flower_Red_3",       red,    new Vector2( 1.5f, -0.5f), 0.14f),
                ("Flower_Cyan_3",      cyan,   new Vector2(-1.6f,  3.2f), 0.14f),
                ("Flower_Pink_3",      pink,   new Vector2(-2.5f, -3.0f), 0.15f)
            };

            for (int i = 0; i < flowers.Length; i++)
            {
                var entry = flowers[i];
                if (entry.Sprite == null)
                {
                    Debug.LogWarning($"[ChubikiSetup] Не найден спрайт для {entry.Name}.");
                    continue;
                }

                var fGo = new GameObject(entry.Name, typeof(SpriteRenderer));
                Undo.RegisterCreatedObjectUndo(fGo, $"Create {entry.Name}");
                fGo.transform.SetParent(meadowGo.transform, worldPositionStays: false);

                float x = Mathf.Clamp(dapCenter.x + entry.Offset.x, -22f, 22f);
                float y = Mathf.Clamp(dapCenter.y + entry.Offset.y, -22f, 22f);
                fGo.transform.position = new Vector3(x, y, 0f);
                fGo.transform.localScale = new Vector3(entry.Scale, entry.Scale, 1f);

                var sr = fGo.GetComponent<SpriteRenderer>();
                sr.sprite = entry.Sprite;
                sr.color = Color.white;
                sr.sortingOrder = -1;
            }

            // 4. Clean SpriteRenderer sortingOrder matching MainMenu.png depth
            SetSortingOrder(chubiksWorld.transform.Find("Plob_NPC"), 1);
            SetSortingOrder(chubiksWorld.transform.Find("Blim_NPC"), 2);
            SetSortingOrder(chubiksWorld.transform.Find("Nano_NPC"), 3);
            SetSortingOrder(chubiksWorld.transform.Find("Dap_NPC"), 3);
            if (playerGo != null) SetSortingOrder(playerGo.transform, 4);

            // 5. Add gray Registration Podium marker on MinimapPanel
            GameObject? canvasGo = GameObject.Find("Canvas");
            if (canvasGo != null)
            {
                Transform? mapTr = canvasGo.transform.Find("MinimapPanel") ?? canvasGo.transform.Find("TopLeftPanel/MinimapPanel");
                if (mapTr != null)
                {
                    RectTransform podiumDot = EnsureMinimapDot(mapTr, "PodiumDot", new Color(0.56f, 0.59f, 0.65f, 1f), 16f);
                    podiumDot.sizeDelta = new Vector2(18f, 8f);
                    podiumDot.SetSiblingIndex(0);

                    var minimapCtrl = mapTr.GetComponent<MinimapController2D>();
                    if (minimapCtrl != null)
                    {
                        var mmSo = new SerializedObject(minimapCtrl);
                        SetObjRef(mmSo, "podiumWorld", regRoot.transform);
                        SetObjRef(mmSo, "podiumDot", podiumDot);
                        mmSo.ApplyModifiedProperties();
                    }
                }
            }

            // 6. Wire Registration Podium & finale arrow beacon onto StoryController
            GameObject? gmGo = GameObject.Find("GameManager");
            if (gmGo != null)
            {
                StoryController? storyCtrl = gmGo.GetComponent<StoryController>();
                if (storyCtrl != null)
                {
                    var storySo = new SerializedObject(storyCtrl);
                    SetObjRef(storySo, "registrationPodiumTransform", regRoot.transform);
                    SetObjRef(storySo, "finaleArrowSprite", LoadFirstSpriteAtPath("Assets/Art/Sprites/floor.png"));
                    storySo.ApplyModifiedProperties();
                }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Подиум регистрации рядом с бабочкой (4.5, -16.5), спавн игрока (4.5, -13.5), финальный маяк, маркер на мини-карте и цветочная поляна у Дапа (13 цветов) готовы и сохранены!");
        }

        private static void SetSortingOrder(Transform? tr, int order)
        {
            if (tr == null) return;
            var sr = tr.GetComponent<SpriteRenderer>();
            if (sr != null)
            {
                Undo.RecordObject(sr, $"Sort {tr.name}");
                sr.sortingOrder = order;
            }
        }

        private static void EnsureLocalSpot(Transform parent, string name, Vector3 localPos)
        {
            Transform? tr = parent.Find(name);
            if (tr == null)
            {
                var go = new GameObject(name);
                Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
                go.transform.SetParent(parent, worldPositionStays: false);
                tr = go.transform;
            }

            Undo.RecordObject(tr, $"Position {name}");
            tr.localPosition = localPos;
        }

        private static Sprite? CreateRegistrationPodiumSprite(string assetPath)
        {
            const int width = 512;
            const int height = 192;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false);

            Color clear = new Color(0f, 0f, 0f, 0f);
            Color shadow = new Color(0.68f, 0.70f, 0.76f, 0.35f);
            Color frontLip = new Color(0.71f, 0.74f, 0.79f, 1f);
            Color topDeck = new Color(0.89f, 0.90f, 0.93f, 1f);
            Color topRim = new Color(0.95f, 0.96f, 0.98f, 1f);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    Color c = clear;

                    // Soft ground shadow ellipse
                    if (InsideEllipse(x, y, 256f, 34f, 232f, 22f))
                    {
                        c = shadow;
                    }

                    // Lower gray front lip (pill shape)
                    if (InsideRoundedRect(x, y, 24f, 36f, 464f, 92f, 44f))
                    {
                        c = frontLip;
                    }

                    // Upper light gray top deck (shifted slightly higher for 2.5D podium depth)
                    if (InsideRoundedRect(x, y, 24f, 64f, 464f, 92f, 44f))
                    {
                        c = topDeck;
                    }

                    // Inner subtle rim highlight on the top deck
                    if (InsideRoundedRect(x, y, 42f, 76f, 428f, 68f, 32f))
                    {
                        c = topRim;
                    }

                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(assetPath) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spritePixelsPerUnit = 100f;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static bool InsideEllipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            return dx * dx + dy * dy <= 1f;
        }

        private static bool InsideRoundedRect(float x, float y, float rx, float ry, float rw, float rh, float radius)
        {
            if (x < rx || x > rx + rw || y < ry || y > ry + rh)
            {
                return false;
            }

            float cx = Mathf.Clamp(x, rx + radius, rx + rw - radius);
            float cy = Mathf.Clamp(y, ry + radius, ry + rh - radius);
            float dx = x - cx;
            float dy = y - cy;
            return dx * dx + dy * dy <= radius * radius;
        }

        [MenuItem("Tools/Chubiki Setup/Polish Ending Menu & Intro Nano")]
        public static void PolishEndingMenuAndIntroNano()
        {
            GameObject? canvasGo = GameObject.Find("Canvas");
            if (canvasGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найден объект Canvas!");
                return;
            }

            // 1. Push Nano higher in Intro so he leaves the viewport completely
            var menuCtrl = canvasGo.GetComponent<MainMenuController2D>();
            if (menuCtrl != null)
            {
                var menuSo = new SerializedObject(menuCtrl);
                SerializedProperty? nanoOffsetProp = menuSo.FindProperty("nanoScatterOffset");
                if (nanoOffsetProp != null)
                {
                    nanoOffsetProp.vector2Value = new Vector2(0f, 1650f);
                }

                menuSo.ApplyModifiedProperties();
            }

            // 2. Solid pastel coral-pink backdrop + crisp white card on VictoryPanel and DefeatPanel
            Color pastelBackdrop = new Color(1.0f, 0.66f, 0.61f, 1.0f);
            Color cardFill = new Color(1.0f, 0.97f, 0.96f, 0.98f);
            Color coralBorder = new Color(0.95f, 0.45f, 0.48f, 1.0f);
            Color darkText = new Color(0.16f, 0.14f, 0.18f, 1.0f);

            Sprite? borderSprite = EnsureSlicedSprite(
                "Assets/Art/UI/KenneyBorders/Double/Border/panel-border-015.png",
                new Vector4(32f, 32f, 32f, 32f));

            StyleEndingPanel(canvasGo.transform.Find("VictoryPanel"), pastelBackdrop, cardFill, coralBorder, darkText, borderSprite);
            StyleEndingPanel(canvasGo.transform.Find("DefeatPanel"), pastelBackdrop, cardFill, coralBorder, darkText, borderSprite);
            StyleEndingPanel(canvasGo.transform.Find("RulesPanel"), pastelBackdrop, cardFill, coralBorder, darkText, borderSprite);
            StyleEndingPanel(canvasGo.transform.Find("SavesPanel"), pastelBackdrop, cardFill, coralBorder, darkText, borderSprite);
            StyleEndingPanel(canvasGo.transform.Find("PauseMenuPanel"), pastelBackdrop, cardFill, coralBorder, darkText, borderSprite);
            StyleEndingPanel(canvasGo.transform.Find("DifficultySelectPanel"), pastelBackdrop, cardFill, coralBorder, darkText, borderSprite);

            // Refresh RulesPanel text with accurate controls, challenges, endings & SQL records
            Transform? rulesTitleTr = canvasGo.transform.Find("RulesPanel/TitleText");
            if (rulesTitleTr != null)
            {
                var rulesTmp = rulesTitleTr.GetComponent<TMP_Text>();
                var rulesRt = rulesTitleTr.GetComponent<RectTransform>();
                if (rulesRt != null)
                {
                    rulesRt.anchoredPosition = new Vector2(0f, 35f);
                    rulesRt.sizeDelta = new Vector2(820f, 360f);
                }

                if (rulesTmp != null)
                {
                    Undo.RecordObject(rulesTmp, "Update RulesPanel Text");
                    rulesTmp.fontSize = 22f;
                    rulesTmp.alignment = TextAlignmentOptions.Center;
                    rulesTmp.color = darkText;
                    rulesTmp.text =
                        "ПРАВИЛА ИГРЫ\n\n" +
                        "• Верни всех 4 Чубиков (Плоб, Блим, Нано, Дап) на серый подиум регистрации внизу карты.\n" +
                        "• WASD / стрелки — ходьба (и ноты в ритм-игре Блима).\n" +
                        "• [E] — поговорить, поймать бабочку, расчистить холм.\n" +
                        "• [Space] — пропустить интро / продолжить диалог. [Esc] — пауза.\n" +
                        "• Уровни: Easy, Medium, Hard. Следи за настроением каждого Чубика!\n" +
                        "• Обидишь одного — он уйдёт. Концовки зависят от состава: 4/4, 3/4, 2/4, 1/4 или 0/4.\n" +
                        "• Рекорды сохраняются в SQLite (таблица Players + GameRecords).";
                }
            }

            // 3. Also ensure holms.png is wired on ChubikChallenge2D
            GameObject? gmGo = GameObject.Find("GameManager");
            if (gmGo != null)
            {
                ChubikChallenge2D? ch = gmGo.GetComponent<ChubikChallenge2D>();
                Sprite? holms = LoadFirstSpriteAtPath("Assets/Art/Sprites/holms.png");
                if (ch != null && holms != null)
                {
                    var chSo = new SerializedObject(ch);
                    SetObjRef(chSo, "hillSprite", holms);
                    chSo.ApplyModifiedProperties();
                }
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Фон концовок (пастельный розово-красный + карточка), высокий вылет Нано в интро и holms.png применены и сохранены!");
        }

        private static void StyleEndingPanel(
            Transform? panelTr,
            Color backdropColor,
            Color cardColor,
            Color borderColor,
            Color textColor,
            Sprite? borderSprite)
        {
            if (panelTr == null)
            {
                return;
            }

            var bgImg = panelTr.GetComponent<Image>();
            if (bgImg != null)
            {
                Undo.RecordObject(bgImg, $"Style {panelTr.name} Backdrop");
                bgImg.sprite = null;
                bgImg.type = Image.Type.Simple;
                bgImg.color = backdropColor;
            }

            Transform? cardTr = panelTr.Find("EndingCard");
            GameObject cardGo = cardTr != null
                ? cardTr.gameObject
                : new GameObject("EndingCard", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            if (cardTr == null)
            {
                Undo.RegisterCreatedObjectUndo(cardGo, $"Create EndingCard on {panelTr.name}");
                cardGo.transform.SetParent(panelTr, worldPositionStays: false);
            }

            cardGo.transform.SetSiblingIndex(0);

            var cardRt = cardGo.GetComponent<RectTransform>();
            if (cardRt != null)
            {
                Undo.RecordObject(cardRt, "Size EndingCard");
                cardRt.anchorMin = new Vector2(0.5f, 0.5f);
                cardRt.anchorMax = new Vector2(0.5f, 0.5f);
                cardRt.pivot = new Vector2(0.5f, 0.5f);
                cardRt.anchoredPosition = Vector2.zero;
                cardRt.sizeDelta = new Vector2(920f, 580f);
            }

            var cardImg = cardGo.GetComponent<Image>();
            if (cardImg != null)
            {
                Undo.RecordObject(cardImg, "Style EndingCard Fill");
                cardImg.sprite = null;
                cardImg.color = cardColor;
                cardImg.raycastTarget = false;
            }

            if (borderSprite != null)
            {
                Transform? frameTr = cardGo.transform.Find("BorderFrame");
                GameObject frameGo = frameTr != null
                    ? frameTr.gameObject
                    : new GameObject("BorderFrame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                if (frameTr == null)
                {
                    Undo.RegisterCreatedObjectUndo(frameGo, "Create EndingCard BorderFrame");
                    frameGo.transform.SetParent(cardGo.transform, worldPositionStays: false);
                }

                var frameRt = frameGo.GetComponent<RectTransform>();
                if (frameRt != null) SetAnchoredRect(frameRt, Vector2.zero, Vector2.one);

                var frameImg = frameGo.GetComponent<Image>();
                if (frameImg != null)
                {
                    frameImg.sprite = borderSprite;
                    frameImg.type = Image.Type.Sliced;
                    frameImg.color = borderColor;
                    frameImg.raycastTarget = false;
                }
            }

            Transform? statsTr = panelTr.Find("VictoryStatsText");
            if (statsTr == null) statsTr = panelTr.Find("DefeatReasonText");
            if (statsTr != null)
            {
                var tmp = statsTr.GetComponent<TMP_Text>();
                if (tmp != null)
                {
                    Undo.RecordObject(tmp, "Contrast Ending Stats Text");
                    tmp.color = textColor;
                }
            }
        }

        [MenuItem("Tools/Chubiki Setup/Wire Holms Hill Sprite")]
        public static void WireHolmsHillSprite()
        {
            GameObject? gmGo = GameObject.Find("GameManager");
            if (gmGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найден объект GameManager!");
                return;
            }

            ChubikChallenge2D? challengeCtrl = gmGo.GetComponent<ChubikChallenge2D>();
            if (challengeCtrl == null)
            {
                Debug.LogError("[ChubikiSetup] На GameManager не найден компонент ChubikChallenge2D!");
                return;
            }

            Sprite? holms = LoadFirstSpriteAtPath("Assets/Art/Sprites/holms.png");
            if (holms == null)
            {
                Debug.LogError("[ChubikiSetup] Не найден спрайт Assets/Art/Sprites/holms.png!");
                return;
            }

            var so = new SerializedObject(challengeCtrl);
            SetObjRef(so, "hillSprite", holms);
            so.ApplyModifiedProperties();

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Спрайт holms.png привязан к ChubikChallenge2D.hillSprite и сцена сохранена!");
        }

        private static Sprite? LoadFirstSpriteAtPath(string assetPath) =>
            AssetDatabase.LoadAllAssetsAtPath(assetPath).OfType<Sprite>().FirstOrDefault();

        [MenuItem("Tools/Chubiki Setup/Sync Natural NPC Final Lines")]
        public static void SyncNaturalNpcFinalLines()
        {
            GameObject? npcRoot = GameObject.Find("ChubiksWorld");
            if (npcRoot == null)
            {
                Debug.LogError("[ChubikiSetup] Не найден объект ChubiksWorld!");
                return;
            }

            SetNpcCompletedReaction(npcRoot, "Plob_NPC", "...Она правда рядом была? Красивая. Спасибо. Пойдём назад, я встану на место.");
            SetNpcCompletedReaction(npcRoot, "Blim_NPC", "...Ладно. Ты правда смотрел. Спасибо, что обратил на меня внимание. Идём уже.");
            SetNpcCompletedReaction(npcRoot, "Nano_NPC", "Ха, я первый! Ладно-ладно, держись рядом, а то ты без меня точно заблудишься.");
            SetNpcCompletedReaction(npcRoot, "Dap_NPC", "Ура, все уже в сборе! Как же здорово вернуться к ребятам!");

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[ChubikiSetup] Финальные реплики всех 4 Чубиков обновлены и сохранены!");
        }

        [MenuItem("Tools/Chubiki Setup/Polish Visuals, 2D Animations & UI Feel")]
        public static void PolishVisualsAnimationsAndUiFeel()
        {
            // 1. Procedural 2D animations & blinking on all 4 NPCs
            GameObject? npcRoot = GameObject.Find("ChubiksWorld");
            int removedMissing = 0;
            if (npcRoot != null)
            {
                foreach (Transform tr in npcRoot.GetComponentsInChildren<Transform>(includeInactive: true))
                {
                    if (tr != null) removedMissing += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);
                }

                ConfigureChubikAnimator(
                    npcRoot.transform.Find("Plob_NPC"),
                    "Assets/Art/Sprites/sadplob.png",
                    "Assets/Art/Sprites/PlobMain.png",
                    "Assets/Art/Sprites/PlobMain1.png",
                    breatheSpeed: 2.1f,
                    breatheAmount: 0.032f,
                    minBlink: 2.8f,
                    maxBlink: 5.0f);
                ConfigureChubikAnimator(
                    npcRoot.transform.Find("Blim_NPC"),
                    "Assets/Art/Sprites/sadblim.png",
                    "Assets/Art/Sprites/BlimMain.png",
                    "Assets/Art/Sprites/BlimMain1.png",
                    breatheSpeed: 2.5f,
                    breatheAmount: 0.036f,
                    minBlink: 2.0f,
                    maxBlink: 4.0f);
                ConfigureChubikAnimator(
                    npcRoot.transform.Find("Nano_NPC"),
                    "Assets/Art/Sprites/sadnano.png",
                    "Assets/Art/Sprites/NanoMain.png",
                    "Assets/Art/Sprites/NanoMain1.png",
                    breatheSpeed: 3.4f,
                    breatheAmount: 0.045f,
                    minBlink: 1.8f,
                    maxBlink: 3.4f);
                ConfigureChubikAnimator(
                    npcRoot.transform.Find("Dap_NPC"),
                    "Assets/Art/Sprites/saddap.png",
                    "Assets/Art/Sprites/PanMain.png",
                    null,
                    breatheSpeed: 2.9f,
                    breatheAmount: 0.048f,
                    minBlink: 3.0f,
                    maxBlink: 5.0f);

                // Компактные хитбоксы по реальному силуэту для удобного подхода со всех сторон
                string[] npcNames = { "Plob_NPC", "Blim_NPC", "Nano_NPC", "Dap_NPC" };
                for (int i = 0; i < npcNames.Length; i++)
                {
                    Transform? tr = npcRoot.transform.Find(npcNames[i]);
                    if (tr != null) FitTightCharacterCollider(tr.gameObject, shrinkX: 0.76f, shrinkY: 0.68f, bottomBias: 0.08f);
                }
                SetNpcCompletedReaction(npcRoot, "Plob_NPC", "...Она правда рядом была? Красивая. Спасибо. Пойдём назад, я встану на место.");
                SetNpcCompletedReaction(npcRoot, "Blim_NPC", "...Ладно. Ты правда смотрел. Спасибо, что обратил на меня внимание. Идём уже.");
                SetNpcCompletedReaction(npcRoot, "Nano_NPC", "Ха, я первый! Ладно-ладно, держись рядом, а то ты без меня точно заблудишься.");
                SetNpcCompletedReaction(npcRoot, "Dap_NPC", "Ура, все уже в сборе! Как же здорово вернуться к ребятам!");
                // Индивидуальные скорости возврата на подиум: Плоб медленный, Нано самый быстрый
                SetNpcReturnSpeed(npcRoot, "Plob_NPC", 2.2f);
                SetNpcReturnSpeed(npcRoot, "Blim_NPC", 4.8f);
                SetNpcReturnSpeed(npcRoot, "Dap_NPC", 5.0f);
                SetNpcReturnSpeed(npcRoot, "Nano_NPC", 9.2f);
            }
            else
            {
                Debug.LogWarning("[ChubikiSetup] Не найден объект ChubiksWorld.");
            }

            GameObject? playerForCol = GameObject.FindGameObjectWithTag("Player");
            if (playerForCol == null) playerForCol = GameObject.Find("Player");
            if (playerForCol != null) FitTightCharacterCollider(playerForCol, shrinkX: 0.72f, shrinkY: 0.62f, bottomBias: 0.12f);

            GameObject? canvasGo = GameObject.Find("Canvas");
            if (canvasGo == null)
            {
                Debug.LogError("[ChubikiSetup] Не найден объект Canvas!");
                return;
            }

            foreach (Transform tr in canvasGo.GetComponentsInChildren<Transform>(includeInactive: true))
            {
                if (tr != null) removedMissing += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);
            }

            if (removedMissing > 0)
            {
                Debug.Log($"[ChubikiSetup] Удалено устаревших ссылок MissingScript: {removedMissing}");
            }

            // 2. Smooth unscaled panel transitions (fade + scale)
            string[] panelNames =
            {
                "DialogueBoxPanel",
                "DifficultySelectPanel",
                "RulesPanel",
                "TutorialPanel",
                "SavesPanel",
                "PauseMenuPanel",
                "VictoryPanel",
                "DefeatPanel"
            };

            for (int i = 0; i < panelNames.Length; i++)
            {
                Transform? panelTr = canvasGo.transform.Find(panelNames[i]);
                if (panelTr != null)
                {
                    EnsurePanelTransition(panelTr.gameObject);
                }
            }

            Transform? loginCardTr = canvasGo.transform.Find("IntroRegistrationPanel/LoginCard");
            if (loginCardTr != null)
            {
                EnsurePanelTransition(loginCardTr.gameObject);
            }

            // 3. Tactile hover/press feel on every Button under Canvas
            Button[] buttons = canvasGo.GetComponentsInChildren<Button>(includeInactive: true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button btn = buttons[i];
                if (btn != null && btn.GetComponent<UiButtonFeel2D>() == null)
                {
                    Undo.AddComponent<UiButtonFeel2D>(btn.gameObject);
                }
            }

            // 4. Joyful idle bounce on Victory mascots
            Transform? victoryGroup = canvasGo.transform.Find("VictoryPanel/VictoryChubiksGroup");
            if (victoryGroup != null)
            {
                for (int i = 0; i < victoryGroup.childCount; i++)
                {
                    Transform child = victoryGroup.GetChild(i);
                    if (child != null && child.GetComponent<UiMascotBounce2D>() == null)
                    {
                        Undo.AddComponent<UiMascotBounce2D>(child.gameObject);
                    }
                }
            }

            // 5. Art Bible styling: soft pastel HUD cards, ALL-PINK DialogueBoxPanel with white text & rounded Nunito font
            Color dialogPink = new Color(0.925f, 0.431f, 0.498f, 0.98f);  // #EC6E7F
            Color dialogBorderWhite = new Color(1.00f, 1.00f, 1.00f, 0.85f);
            Color dialogHeaderLight = new Color(1.00f, 0.82f, 0.86f, 0.65f);
            Color dialogHintWhite = new Color(1.00f, 1.00f, 1.00f, 0.88f);
            Color hudCreamFill = new Color(1.00f, 0.976f, 0.969f, 0.95f); // #FFF9F7
            Color minimapFill = new Color(1.00f, 0.976f, 0.969f, 0.94f);  // #FFF9F7
            Color coralBorder = new Color(0.96f, 0.545f, 0.557f, 1.0f);   // #F58B8E
            Color narratorBadge = Color.white;                            // #FFFFFF
            Color narratorText = new Color(0.122f, 0.106f, 0.141f, 1.0f); // #1F1B24
            Color choiceFill = new Color(0.76f, 0.27f, 0.37f, 0.72f);   // мягкий полупрозрачный розовый
            Color choiceHover = new Color(0.72f, 0.23f, 0.33f, 0.88f);
            Color choicePress = new Color(0.64f, 0.18f, 0.28f, 1.00f);
            Color choiceBorderWhite = new Color(1.00f, 1.00f, 1.00f, 0.55f);
            Color darkText = new Color(0.129f, 0.114f, 0.149f, 1.0f);     // #211D26
            Color timerMuted = new Color(0.42f, 0.345f, 0.376f, 1.0f);    // #6B5860
            Color shadowColor = new Color(0.20f, 0.12f, 0.16f, 0.16f);

            Sprite? borderSprite = EnsureSlicedSprite(
                "Assets/Art/UI/KenneyBorders/Double/Border/panel-border-015.png",
                new Vector4(32f, 32f, 32f, 32f));
            Sprite? dialogPanelSprite = CreateCrispRoundedRectSprite("Assets/Art/UI/ChubikiDialogFill.png", borderOnly: false);
            Sprite? dialogBorderSprite = CreateCrispRoundedRectSprite("Assets/Art/UI/ChubikiDialogBorder.png", borderOnly: true);

            // 5a. TopLeftPanel — текст «Чубики: 0/4» и «Подсказки» без окна/рамки, в розовом цвете с мягкой тенью
            Transform? topLeft = canvasGo.transform.Find("TopLeftPanel");
            if (topLeft != null)
            {
                var tlRt = topLeft.GetComponent<RectTransform>();
                if (tlRt != null)
                {
                    Undo.RecordObject(tlRt, "Layout TopLeftPanel");
                    tlRt.anchorMin = new Vector2(0f, 1f);
                    tlRt.anchorMax = new Vector2(0f, 1f);
                    tlRt.pivot = new Vector2(0f, 1f);
                    tlRt.anchoredPosition = new Vector2(205f, -20f);
                    tlRt.sizeDelta = new Vector2(560f, 134f);
                }

                // Убираем подложку и рамку окна у подсказок
                Transform? oldBackdrop = topLeft.Find("HudBackdrop");
                if (oldBackdrop != null) Undo.DestroyObjectImmediate(oldBackdrop.gameObject);
                Transform? oldBorder = topLeft.Find("BorderFrame");
                if (oldBorder != null) Undo.DestroyObjectImmediate(oldBorder.gameObject);

                var tlImg = topLeft.GetComponent<Image>();
                if (tlImg != null)
                {
                    Undo.RecordObject(tlImg, "Clear TopLeftPanel Background");
                    tlImg.enabled = false;
                    tlImg.color = Color.clear;
                    tlImg.raycastTarget = false;
                }

                var tlShadow = topLeft.GetComponent<Shadow>();
                if (tlShadow != null)
                {
                    Undo.RecordObject(tlShadow, "Disable TopLeftPanel Shadow");
                    tlShadow.enabled = false;
                }

                Color hudSoftPink = new Color(0.925f, 0.365f, 0.510f, 1.0f);   // #EC5D82
                Color hudTextGlow = new Color(1.00f, 1.00f, 1.00f, 0.85f);

                ConfigureTopCornerLabel(
                    topLeft.Find("ProgressText"),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(8f, -6f),
                    new Vector2(544f, 40f),
                    30f,
                    TextAlignmentOptions.MidlineLeft);

                Transform? progressTr = topLeft.Find("ProgressText");
                if (progressTr != null)
                {
                    var pTmp = progressTr.GetComponent<TMP_Text>();
                    if (pTmp != null) pTmp.fontStyle = FontStyles.Bold;
                    Shadow pShadow = progressTr.GetComponent<Shadow>() ?? Undo.AddComponent<Shadow>(progressTr.gameObject);
                    pShadow.effectColor = hudTextGlow;
                    pShadow.effectDistance = new Vector2(1.5f, -1.5f);
                    pShadow.useGraphicAlpha = true;
                }

                ConfigureTopCornerLabel(
                    topLeft.Find("HintText"),
                    new Vector2(0f, 1f),
                    new Vector2(0f, 1f),
                    new Vector2(8f, -48f),
                    new Vector2(544f, 82f),
                    24f,
                    TextAlignmentOptions.TopLeft);

                Transform? hintLblTr = topLeft.Find("HintText");
                if (hintLblTr != null)
                {
                    var hTmp = hintLblTr.GetComponent<TMP_Text>();
                    if (hTmp != null)
                    {
                        hTmp.enableAutoSizing = true;
                        hTmp.fontSizeMin = 19f;
                        hTmp.fontSizeMax = 24f;
                    }
                    Shadow hShadow = hintLblTr.GetComponent<Shadow>() ?? Undo.AddComponent<Shadow>(hintLblTr.gameObject);
                    hShadow.effectColor = hudTextGlow;
                    hShadow.effectDistance = new Vector2(1.5f, -1.5f);
                    hShadow.useGraphicAlpha = true;
                }

                SetTmpColor(topLeft.Find("ProgressText"), hudSoftPink);
                SetTmpColor(topLeft.Find("HintText"), hudSoftPink);
            }

            // 5b. TopRightPanel (symmetric height 144px, larger fonts)
            Transform? topRight = canvasGo.transform.Find("TopRightPanel");
            if (topRight != null)
            {
                var trRt = topRight.GetComponent<RectTransform>();
                if (trRt != null)
                {
                    Undo.RecordObject(trRt, "Layout TopRightPanel");
                    trRt.anchorMin = new Vector2(1f, 1f);
                    trRt.anchorMax = new Vector2(1f, 1f);
                    trRt.pivot = new Vector2(1f, 1f);
                    trRt.anchoredPosition = new Vector2(-20f, -20f);
                    trRt.sizeDelta = new Vector2(390f, 144f);
                }

                Transform? sliderTr = topRight.Find("MoodSlider");
                if (sliderTr != null)
                {
                    var sliderRt = sliderTr.GetComponent<RectTransform>();
                    if (sliderRt != null)
                    {
                        Undo.RecordObject(sliderRt, "Layout MoodSlider");
                        sliderRt.anchorMin = new Vector2(1f, 1f);
                        sliderRt.anchorMax = new Vector2(1f, 1f);
                        sliderRt.pivot = new Vector2(1f, 1f);
                        sliderRt.anchoredPosition = new Vector2(-18f, -16f);
                        sliderRt.sizeDelta = new Vector2(354f, 26f);
                    }

                    // Обновляем градиент шкалы настроения по цветам 4 Чубиков: розовый → синий → жёлтый → оранжевый
                    Directory.CreateDirectory("Assets/Art/UI");
                    Sprite? moodGradient = CreateGradientBarSprite("Assets/Art/UI/MoodBarGradient.png");
                    Transform? fillTr = sliderTr.Find("Fill Area/Fill");
                    if (fillTr != null && moodGradient != null)
                    {
                        var fillImg = fillTr.GetComponent<Image>();
                        if (fillImg != null)
                        {
                            Undo.RecordObject(fillImg, "Apply 4-Chubik Mood Gradient");
                            fillImg.sprite = moodGradient;
                            fillImg.type = Image.Type.Simple;
                            fillImg.color = Color.white;
                        }
                    }
                }

                ConfigureTopCornerLabel(
                    topRight.Find("MoodLabelText"),
                    new Vector2(1f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(-18f, -50f),
                    new Vector2(354f, 38f),
                    24f,
                    TextAlignmentOptions.MidlineRight);

                Transform? moodLblTr = topRight.Find("MoodLabelText");
                if (moodLblTr != null)
                {
                    var mTmp = moodLblTr.GetComponent<TMP_Text>();
                    if (mTmp != null)
                    {
                        mTmp.fontStyle = FontStyles.Bold;
                        mTmp.enableAutoSizing = true;
                        mTmp.fontSizeMin = 18f;
                        mTmp.fontSizeMax = 24f;
                    }
                }

                ConfigureTopCornerLabel(
                    topRight.Find("TimerText"),
                    new Vector2(1f, 1f),
                    new Vector2(1f, 1f),
                    new Vector2(-18f, -92f),
                    new Vector2(354f, 36f),
                    24f,
                    TextAlignmentOptions.MidlineRight);

                SetTmpColor(topRight.Find("MoodLabelText"), darkText);
                SetTmpColor(topRight.Find("TimerText"), timerMuted);

                if (borderSprite != null)
                {
                    EnsureHudBackdrop(topRight, hudCreamFill, coralBorder, borderSprite, shadowColor);
                }
            }

            // 5c. MinimapPanel matching cream & coral style + isolated sub-Canvas (prevents full-Canvas rebuilds while walking)
            Transform? minimapTr = canvasGo.transform.Find("MinimapPanel");
            if (minimapTr != null)
            {
                if (minimapTr.GetComponent<Canvas>() == null)
                {
                    Undo.AddComponent<Canvas>(minimapTr.gameObject);
                }

                var mmImg = minimapTr.GetComponent<Image>();
                if (mmImg != null)
                {
                    Undo.RecordObject(mmImg, "Style MinimapPanel Fill");
                    mmImg.color = minimapFill;
                }

                EnsureSoftShadow(minimapTr.gameObject, shadowColor);
                Transform? mmBorder = minimapTr.Find("BorderFrame");
                if (mmBorder == null) mmBorder = minimapTr.Find("Border");
                if (mmBorder != null)
                {
                    var bImg = mmBorder.GetComponent<Image>();
                    if (bImg != null)
                    {
                        Undo.RecordObject(bImg, "Style MinimapPanel Border");
                        bImg.color = coralBorder;
                    }
                }
                else if (borderSprite != null)
                {
                    EnsureBorderFrame(minimapTr, "BorderFrame", borderSprite, coralBorder, Vector2.zero, Vector2.zero, 4.5f);
                }

                // Делаем точку бабочки на мини-карте крупнее и ярче, чтобы игрок сразу её видел
                Transform? bfDotTr = minimapTr.Find("ButterflyDot");
                if (bfDotTr != null)
                {
                    var bfRt = bfDotTr.GetComponent<RectTransform>();
                    if (bfRt != null)
                    {
                        Undo.RecordObject(bfRt, "Enlarge ButterflyDot");
                        bfRt.sizeDelta = new Vector2(12f, 12f);
                    }
                    var bfImg = bfDotTr.GetComponent<Image>();
                    if (bfImg != null)
                    {
                        Undo.RecordObject(bfImg, "Brighten ButterflyDot");
                        bfImg.color = new Color(0.133f, 0.827f, 0.933f, 1f); // #22D3EE
                    }
                }
            }

            // 5d. Крупное прямоугольное диалоговое окно (1620x380) из ассета KenneyBorders Double (panel-015)
            Transform? boxTr = canvasGo.transform.Find("DialogueBoxPanel");
            if (boxTr != null)
            {
                var boxRt = boxTr.GetComponent<RectTransform>();
                if (boxRt != null)
                {
                    Undo.RecordObject(boxRt, "Layout DialogueBoxPanel Fixed Grid");
                    boxRt.anchorMin = new Vector2(0.5f, 0f);
                    boxRt.anchorMax = new Vector2(0.5f, 0f);
                    boxRt.pivot = new Vector2(0.5f, 0f);
                    boxRt.anchoredPosition = new Vector2(0f, 24f);
                    boxRt.sizeDelta = new Vector2(1620f, 380f);
                }

                var boxImg = boxTr.GetComponent<Image>();
                if (boxImg != null)
                {
                    Undo.RecordObject(boxImg, "Style DialogueBoxPanel Pink Fill");
                    boxImg.sprite = dialogPanelSprite;
                    boxImg.type = dialogPanelSprite != null ? Image.Type.Sliced : Image.Type.Simple;
                    boxImg.pixelsPerUnitMultiplier = 1.0f;
                    boxImg.color = dialogPink;
                }

                Shadow? boxShadow = boxTr.GetComponent<Shadow>();
                if (boxShadow == null)
                {
                    boxShadow = Undo.AddComponent<Shadow>(boxTr.gameObject);
                }

                boxShadow.effectDistance = new Vector2(0f, -6f);
                boxShadow.effectColor = shadowColor;
                boxShadow.useGraphicAlpha = true;

                Sprite? activeDialogBorder = dialogBorderSprite != null ? dialogBorderSprite : borderSprite;
                if (activeDialogBorder != null)
                {
                    EnsureBorderFrame(boxTr, "BorderFrame", activeDialogBorder, dialogBorderWhite, Vector2.zero, Vector2.zero, 1.0f);
                }

                // Decorative light-pink bar inside DialogueBoxPanel
                Transform? accentTr = boxTr.Find("HeaderAccentBar");
                GameObject accentGo = accentTr != null
                    ? accentTr.gameObject
                    : new GameObject("HeaderAccentBar", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                if (accentTr == null)
                {
                    Undo.RegisterCreatedObjectUndo(accentGo, "Create HeaderAccentBar");
                    accentGo.transform.SetParent(boxTr, worldPositionStays: false);
                }

                var accentRt = accentGo.GetComponent<RectTransform>();
                if (accentRt != null)
                {
                    accentRt.anchorMin = new Vector2(0f, 1f);
                    accentRt.anchorMax = new Vector2(1f, 1f);
                    accentRt.pivot = new Vector2(0.5f, 1f);
                    accentRt.offsetMin = new Vector2(6f, -8f);
                    accentRt.offsetMax = new Vector2(-6f, -2f);
                }

                var accentImg = accentGo.GetComponent<Image>();
                if (accentImg != null)
                {
                    accentImg.sprite = null;
                    accentImg.color = dialogHeaderLight;
                    accentImg.raycastTarget = false;
                }

                // Floating white SpeakerBadge tab on top-left edge (never overlaps dialogue body)
                Transform? badgeTr = boxTr.Find("SpeakerBadge");
                GameObject badgeGo = badgeTr != null
                    ? badgeTr.gameObject
                    : new GameObject("SpeakerBadge", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                if (badgeTr == null)
                {
                    Undo.RegisterCreatedObjectUndo(badgeGo, "Create SpeakerBadge");
                    badgeGo.transform.SetParent(boxTr, worldPositionStays: false);
                }

                var badgeRt = badgeGo.GetComponent<RectTransform>();
                if (badgeRt != null)
                {
                    badgeRt.anchorMin = new Vector2(0f, 1f);
                    badgeRt.anchorMax = new Vector2(0f, 1f);
                    badgeRt.pivot = new Vector2(0f, 0.5f);
                    badgeRt.anchoredPosition = new Vector2(36f, 2f);
                    badgeRt.sizeDelta = new Vector2(310f, 56f);
                }

                var badgeImg = badgeGo.GetComponent<Image>();
                if (badgeImg != null)
                {
                    badgeImg.sprite = dialogPanelSprite;
                    badgeImg.type = dialogPanelSprite != null ? Image.Type.Sliced : Image.Type.Simple;
                    badgeImg.pixelsPerUnitMultiplier = 1.0f;
                    badgeImg.color = narratorBadge;
                    badgeImg.raycastTarget = false;
                }

                Sprite? activeBadgeBorder = dialogBorderSprite != null ? dialogBorderSprite : borderSprite;
                if (activeBadgeBorder != null)
                {
                    EnsureBorderFrame(badgeGo.transform, "BorderFrame", activeBadgeBorder, dialogPink, Vector2.zero, Vector2.zero, 1.0f);
                }

                EnsureSoftShadow(badgeGo, shadowColor);

                // Wire dialogueSpeakerBadge & attach procedural ChubikiAudioManager2D on GameManager
                GameObject? gmObj = GameObject.Find("GameManager");
                if (gmObj != null)
                {
                    StoryController? sc = gmObj.GetComponent<StoryController>();
                    if (sc != null)
                    {
                        var scSo = new SerializedObject(sc);
                        if (badgeImg != null) SetObjRef(scSo, "dialogueSpeakerBadge", badgeImg);
                        GameObject? meadowObj = GameObject.Find("DapFlowerMeadow");
                        if (meadowObj != null) SetObjRef(scSo, "dapFlowerMeadow", meadowObj.transform);
                        ButterflyPickup2D? bfPickup = Object.FindAnyObjectByType<ButterflyPickup2D>();
                        if (bfPickup != null) SetObjRef(scSo, "butterflyItem", bfPickup);
                        scSo.ApplyModifiedProperties();
                        EditorUtility.SetDirty(sc);
                    }

                    if (gmObj.GetComponent<ChubikiAudioManager2D>() == null)
                    {
                        Undo.AddComponent<ChubikiAudioManager2D>(gmObj);
                    }
                }

                Transform? speakerTr = boxTr.Find("SpeakerNameText");
                if (speakerTr != null)
                {
                    var spRt = speakerTr.GetComponent<RectTransform>();
                    if (spRt != null)
                    {
                        spRt.anchorMin = new Vector2(0f, 1f);
                        spRt.anchorMax = new Vector2(0f, 1f);
                        spRt.pivot = new Vector2(0f, 0.5f);
                        spRt.anchoredPosition = new Vector2(36f, 2f);
                        spRt.sizeDelta = new Vector2(310f, 56f);
                    }

                    var spTmp = speakerTr.GetComponent<TMP_Text>();
                    if (spTmp != null)
                    {
                        Undo.RecordObject(spTmp, "Style SpeakerNameText");
                        spTmp.fontSize = 32f;
                        spTmp.enableAutoSizing = true;
                        spTmp.fontSizeMin = 22f;
                        spTmp.fontSizeMax = 32f;
                        spTmp.fontStyle = FontStyles.Bold;
                        spTmp.alignment = TextAlignmentOptions.Center;
                        spTmp.color = narratorText;
                    }
                }

                Transform? hintTr = boxTr.Find("DialogueNextHintText");
                if (hintTr != null)
                {
                    var hRt = hintTr.GetComponent<RectTransform>();
                    if (hRt != null)
                    {
                        hRt.anchorMin = new Vector2(1f, 1f);
                        hRt.anchorMax = new Vector2(1f, 1f);
                        hRt.pivot = new Vector2(1f, 1f);
                        hRt.anchoredPosition = new Vector2(-36f, -14f);
                        hRt.sizeDelta = new Vector2(480f, 36f);
                    }

                    var hintTmp = hintTr.GetComponent<TMP_Text>();
                    if (hintTmp != null)
                    {
                        Undo.RecordObject(hintTmp, "Style DialogueNextHintText");
                        hintTmp.fontSize = 22f;
                        hintTmp.alignment = TextAlignmentOptions.MidlineRight;
                        hintTmp.color = dialogHintWhite;
                    }
                }

                Transform? bodyTr = boxTr.Find("DialogueText");
                if (bodyTr != null)
                {
                    var bRt = bodyTr.GetComponent<RectTransform>();
                    if (bRt != null)
                    {
                        bRt.anchorMin = new Vector2(0f, 1f);
                        bRt.anchorMax = new Vector2(1f, 1f);
                        bRt.pivot = new Vector2(0.5f, 1f);
                        bRt.offsetMin = new Vector2(48f, -206f);
                        bRt.offsetMax = new Vector2(-48f, -54f);
                    }

                    var bodyTmp = bodyTr.GetComponent<TMP_Text>();
                    if (bodyTmp != null)
                    {
                        Undo.RecordObject(bodyTmp, "Style DialogueText");
                        bodyTmp.fontSize = 32f;
                        bodyTmp.enableAutoSizing = true;
                        bodyTmp.fontSizeMin = 24f;
                        bodyTmp.fontSizeMax = 32f;
                        bodyTmp.lineSpacing = 6f;
                        bodyTmp.alignment = TextAlignmentOptions.Center;
                        bodyTmp.textWrappingMode = TextWrappingModes.Normal;
                        bodyTmp.color = Color.white;
                    }
                }

                // Создаём третью кнопку выбора (ChoiceBtn_2) для подсказок Плоба (Дап / Нано / Блим)
                Transform? btn2Tr = boxTr.Find("ChoiceBtn_2");
                if (btn2Tr == null)
                {
                    Transform? templateBtn = boxTr.Find("ChoiceBtn_1");
                    if (templateBtn != null)
                    {
                        GameObject clone = Object.Instantiate(templateBtn.gameObject, boxTr);
                        clone.name = "ChoiceBtn_2";
                        Undo.RegisterCreatedObjectUndo(clone, "Create ChoiceBtn_2");
                        btn2Tr = clone.transform;
                    }
                }

                // Варианты ответа: выше по вертикали (60px), по горизонтали подгоняются под текст в StoryController
                Sprite? choiceBorder = dialogBorderSprite != null ? dialogBorderSprite : borderSprite;
                LayoutFixedChoiceButton(boxTr.Find("ChoiceBtn_0"), 92f, 152f, choiceFill, choiceHover, choicePress, choiceBorderWhite, Color.white, choiceBorder, dialogPanelSprite);
                LayoutFixedChoiceButton(boxTr.Find("ChoiceBtn_1"), 22f, 82f, choiceFill, choiceHover, choicePress, choiceBorderWhite, Color.white, choiceBorder, dialogPanelSprite);
                if (btn2Tr != null)
                {
                    LayoutFixedChoiceButton(btn2Tr, 48f, 108f, choiceFill, choiceHover, choicePress, choiceBorderWhite, Color.white, choiceBorder, dialogPanelSprite);
                    btn2Tr.gameObject.SetActive(false);

                    GameObject? gmForBtn2 = GameObject.Find("GameManager");
                    StoryController? scForBtn2 = gmForBtn2 != null ? gmForBtn2.GetComponent<StoryController>() : null;
                    Button? b2 = btn2Tr.GetComponent<Button>();
                    TMP_Text? b2Lbl = btn2Tr.Find("Label")?.GetComponent<TMP_Text>();
                    if (scForBtn2 != null && b2 != null)
                    {
                        var scBtnSo = new SerializedObject(scForBtn2);
                        SetObjRef(scBtnSo, "choiceButton2", b2);
                        if (b2Lbl != null) SetObjRef(scBtnSo, "choiceButton2Text", b2Lbl);
                        scBtnSo.ApplyModifiedProperties();
                        EditorUtility.SetDirty(scForBtn2);
                    }
                }

                // Deterministic layer order inside DialogueBoxPanel
                SetSiblingIfExists(boxTr.Find("BorderFrame"), 0);
                SetSiblingIfExists(boxTr.Find("HeaderAccentBar"), 1);
                SetSiblingIfExists(boxTr.Find("SpeakerBadge"), 2);
                SetSiblingIfExists(boxTr.Find("SpeakerNameText"), 3);
                SetSiblingIfExists(boxTr.Find("DialogueNextHintText"), 4);
                SetSiblingIfExists(boxTr.Find("DialogueText"), 5);
                SetSiblingIfExists(boxTr.Find("ChoiceBtn_0"), 6);
                SetSiblingIfExists(boxTr.Find("ChoiceBtn_1"), 7);
                SetSiblingIfExists(boxTr.Find("ChoiceBtn_2"), 8);
            }

            // 5e. Enlarge fonts, build centered scrollable 100-record table & apply rounded Nunito-SemiBold TMP font across the entire Canvas
            EnlargeSecondaryPanelFonts(canvasGo.transform);
            TMP_FontAsset? roundedFont = EnsureRoundedTmpFontAsset();
            BuildScrollableRecordsTable(canvasGo, borderSprite, roundedFont);
            BuildOrganicRulesPanel(canvasGo, dialogPanelSprite, dialogBorderSprite, roundedFont);
            BuildOrganicTutorialPanel(canvasGo, dialogPanelSprite, dialogBorderSprite, roundedFont);
            int fontUpdatedCount = 0;
            if (roundedFont != null)
            {
                TMP_Text[] allTexts = canvasGo.GetComponentsInChildren<TMP_Text>(includeInactive: true);
                for (int i = 0; i < allTexts.Length; i++)
                {
                    TMP_Text txt = allTexts[i];
                    if (txt != null)
                    {
                        Undo.RecordObject(txt, "Apply Rounded Nunito Font");
                        txt.font = roundedFont;
                        if (roundedFont.material != null) txt.fontSharedMaterial = roundedFont.material;
                        EditorUtility.SetDirty(txt);
                        fontUpdatedCount++;
                    }
                }
            }

            // Гарантируем чистое начальное состояние UI при сохранении сцены (никакого мелькания панелей при старте)
            string[] startHiddenPanels =
            {
                "DialogueBoxPanel", "TutorialPanel", "IntroRegistrationPanel", "DifficultySelectPanel",
                "RulesPanel", "SavesPanel", "PauseMenuPanel", "VictoryPanel", "DefeatPanel",
                "TopLeftPanel", "TopRightPanel", "MinimapPanel"
            };
            for (int i = 0; i < startHiddenPanels.Length; i++)
            {
                Transform? p = canvasGo.transform.Find(startHiddenPanels[i]);
                if (p != null) p.gameObject.SetActive(false);
            }
            Transform? dbStart = canvasGo.transform.Find("DialogueBoxPanel");
            if (dbStart != null)
            {
                for (int i = 0; i < 3; i++)
                {
                    Transform? c = dbStart.Find($"ChoiceBtn_{i}");
                    if (c != null) c.gameObject.SetActive(false);
                }
            }
            Transform? mmStart = canvasGo.transform.Find("MainMenu");
            if (mmStart == null) mmStart = canvasGo.transform.Find("MainMenuPanel");
            if (mmStart != null)
            {
                MainMenuController2D.ApplyFixedMainMenuButtonLayout(mmStart);
                for (int i = 0; i < MainMenuController2D.MainMenuButtonLayout.Length; i++)
                {
                    Transform? btnTr = mmStart.Find(MainMenuController2D.MainMenuButtonLayout[i].Name);
                    RectTransform? btnRt = btnTr != null ? btnTr.GetComponent<RectTransform>() : null;
                    if (btnRt != null) EditorUtility.SetDirty(btnRt);
                }
                mmStart.gameObject.SetActive(true);
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            Debug.Log($"[ChubikiSetup] Готово: розовое окно диалога с белым текстом, округлый шрифт Nunito ({fontUpdatedCount} текстов), процедурный звук (ChubikiAudioManager2D), SpeakerBadge и плавные анимации ({panelNames.Length} панелей, {buttons.Length} кнопок)!");
        }

        private static TMP_FontAsset? EnsureRoundedTmpFontAsset()
        {
            const string targetAssetPath = "Assets/Art/Fonts/ChubikiRounded SDF.asset";
            TMP_FontAsset? existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(targetAssetPath);
            if (existing != null)
            {
                return existing;
            }

            string[] candidates =
            {
                "Assets/Art/Fonts/Nunito-SemiBold.ttf",
                "Assets/Art/Fonts/Nunito.ttf"
            };

            Font? sourceFont = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                sourceFont = AssetDatabase.LoadAssetAtPath<Font>(candidates[i]);
                if (sourceFont != null)
                {
                    break;
                }
            }

            if (sourceFont == null && Directory.Exists("Assets/Art/Fonts"))
            {
                string[] files = Directory.GetFiles("Assets/Art/Fonts", "*.ttf");
                if (files.Length > 0)
                {
                    sourceFont = AssetDatabase.LoadAssetAtPath<Font>(files[0].Replace('\\', '/'));
                }
            }

            if (sourceFont == null)
            {
                Debug.LogWarning("[ChubikiSetup] Не найден TTF-файл шрифта в Assets/Art/Fonts/.");
                return null;
            }

            TMP_FontAsset? fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceFont,
                72,
                7,
                UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                1024,
                1024,
                AtlasPopulationMode.Dynamic,
                enableMultiAtlasSupport: true);

            if (fontAsset == null)
            {
                Debug.LogWarning("[ChubikiSetup] Не удалось создать TMP_FontAsset из " + sourceFont.name);
                return null;
            }

            fontAsset.name = "ChubikiRounded SDF";
            AssetDatabase.CreateAsset(fontAsset, targetAssetPath);

            if (fontAsset.material != null)
            {
                fontAsset.material.name = fontAsset.name + " Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }

            if (fontAsset.atlasTexture != null)
            {
                fontAsset.atlasTexture.name = fontAsset.name + " Atlas";
                AssetDatabase.AddObjectToAsset(fontAsset.atlasTexture, fontAsset);
            }

            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            Debug.Log($"[ChubikiSetup] Создан округлый SDF-шрифт: {targetAssetPath} (из {sourceFont.name}).");
            return fontAsset;
        }

        private static void BuildScrollableRecordsTable(
            GameObject canvasGo,
            Sprite? borderSprite,
            TMP_FontAsset? roundedFont)
        {
            Transform? savesTr = canvasGo.transform.Find("SavesPanel");
            if (savesTr == null)
            {
                return;
            }

            MainMenuController2D? menuCtrl = canvasGo.GetComponent<MainMenuController2D>();
            Color cardPink = new Color(0.925f, 0.431f, 0.498f, 0.98f);   // #EC6E7F
            Color headerPink = new Color(0.831f, 0.322f, 0.400f, 1.0f);  // #D45266
            Color whiteSoft = new Color(1f, 1f, 1f, 0.85f);
            Color shadowColor = new Color(0.20f, 0.12f, 0.16f, 0.18f);

            // 1. Centered EndingCard (1220x760)
            GameObject cardGo = EnsureUiChild(savesTr, "EndingCard", typeof(Image));
            cardGo.transform.SetSiblingIndex(0);
            var cardRt = cardGo.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.anchoredPosition = Vector2.zero;
            cardRt.sizeDelta = new Vector2(1220f, 760f);

            var cardImg = cardGo.GetComponent<Image>();
            cardImg.sprite = null;
            cardImg.color = cardPink;
            cardImg.raycastTarget = false;
            EnsureSoftShadow(cardGo, shadowColor);

            if (borderSprite != null)
            {
                EnsureBorderFrame(cardGo.transform, "BorderFrame", borderSprite, whiteSoft, Vector2.zero, Vector2.zero, 3.5f);
            }

            // 2. TitleText inside card top
            Transform? titleTr = savesTr.Find("TitleText");
            if (titleTr == null) titleTr = cardGo.transform.Find("TitleText");
            if (titleTr != null)
            {
                titleTr.SetParent(cardGo.transform, worldPositionStays: false);
                var tRt = titleTr.GetComponent<RectTransform>();
                tRt.anchorMin = new Vector2(0.5f, 0.5f);
                tRt.anchorMax = new Vector2(0.5f, 0.5f);
                tRt.pivot = new Vector2(0.5f, 0.5f);
                tRt.anchoredPosition = new Vector2(0f, 326f);
                tRt.sizeDelta = new Vector2(1080f, 50f);

                var tTmp = titleTr.GetComponent<TMP_Text>();
                if (tTmp != null)
                {
                    tTmp.text = "ТАБЛИЦА РЕКОРДОВ (ДО 100)";
                    tTmp.fontSize = 36f;
                    tTmp.fontStyle = FontStyles.Bold;
                    tTmp.alignment = TextAlignmentOptions.Center;
                    tTmp.color = Color.white;
                    if (roundedFont != null) tTmp.font = roundedFont;
                }
            }

            // Hide legacy static SavesListText
            Transform? oldListTr = savesTr.Find("SavesListText");
            if (oldListTr != null)
            {
                oldListTr.gameObject.SetActive(false);
            }

            // 3. Subtitle meta text (players count & loaded records)
            GameObject metaGo = EnsureUiChild(cardGo.transform, "SavesMetaText", typeof(TextMeshProUGUI));
            var metaRt = metaGo.GetComponent<RectTransform>();
            metaRt.anchorMin = new Vector2(0.5f, 0.5f);
            metaRt.anchorMax = new Vector2(0.5f, 0.5f);
            metaRt.pivot = new Vector2(0.5f, 0.5f);
            metaRt.anchoredPosition = new Vector2(0f, 282f);
            metaRt.sizeDelta = new Vector2(1080f, 34f);

            var metaTmp = metaGo.GetComponent<TextMeshProUGUI>();
            metaTmp.text = "Показано записей: 0 (до 100)";
            metaTmp.fontSize = 22f;
            metaTmp.alignment = TextAlignmentOptions.Center;
            metaTmp.color = new Color(1f, 1f, 1f, 0.90f);
            metaTmp.raycastTarget = false;
            if (roundedFont != null) metaTmp.font = roundedFont;

            // 4. Fixed table header matching row column anchors
            GameObject headerGo = EnsureUiChild(cardGo.transform, "TableHeader", typeof(Image));
            var headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0.5f, 0.5f);
            headerRt.anchorMax = new Vector2(0.5f, 0.5f);
            headerRt.pivot = new Vector2(0.5f, 0.5f);
            headerRt.anchoredPosition = new Vector2(-12f, 232f);
            headerRt.sizeDelta = new Vector2(1096f, 44f);

            var headerImg = headerGo.GetComponent<Image>();
            headerImg.sprite = null;
            headerImg.color = headerPink;
            headerImg.raycastTarget = false;

            CreateHeaderCell(headerGo.transform, "H_Rank", "#", 0.00f, 0.06f, TextAlignmentOptions.Center, roundedFont);
            CreateHeaderCell(headerGo.transform, "H_Player", "Игрок", 0.06f, 0.25f, TextAlignmentOptions.MidlineLeft, roundedFont);
            CreateHeaderCell(headerGo.transform, "H_Ending", "Концовка", 0.25f, 0.57f, TextAlignmentOptions.MidlineLeft, roundedFont);
            CreateHeaderCell(headerGo.transform, "H_Found", "Собрано", 0.57f, 0.70f, TextAlignmentOptions.Center, roundedFont);
            CreateHeaderCell(headerGo.transform, "H_Time", "Время", 0.70f, 0.85f, TextAlignmentOptions.Center, roundedFont);
            CreateHeaderCell(headerGo.transform, "H_Diff", "Сложность", 0.85f, 1.00f, TextAlignmentOptions.Center, roundedFont);

            // 5. ScrollView (Viewport + RectMask2D + Content + Permanent WHITE Scrollbar)
            GameObject scrollGo = EnsureUiChild(cardGo.transform, "RecordsScrollView", typeof(ScrollRect));
            var scrollRt = scrollGo.GetComponent<RectTransform>();
            scrollRt.anchorMin = new Vector2(0.5f, 0.5f);
            scrollRt.anchorMax = new Vector2(0.5f, 0.5f);
            scrollRt.pivot = new Vector2(0.5f, 0.5f);
            scrollRt.anchoredPosition = new Vector2(0f, -16f);
            scrollRt.sizeDelta = new Vector2(1120f, 444f);

            // Viewport receives drag & clips cleanly with RectMask2D
            GameObject viewportGo = EnsureUiChild(scrollGo.transform, "Viewport", typeof(Image), typeof(RectMask2D));
            var vpRt = viewportGo.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero;
            vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = Vector2.zero;
            vpRt.offsetMax = new Vector2(-24f, 0f);

            var vpImg = viewportGo.GetComponent<Image>();
            vpImg.sprite = null;
            vpImg.color = new Color(0f, 0f, 0f, 0f);
            vpImg.raycastTarget = true;

            // Content stretches across Viewport width and grows downward
            GameObject contentGo = EnsureUiChild(viewportGo.transform, "Content", typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            var contentRt = contentGo.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;

            var vlg = contentGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 6f;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = contentGo.GetComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Vertical Scrollbar with crisp WHITE handle on the right
            GameObject sbGo = EnsureUiChild(scrollGo.transform, "ScrollbarVertical", typeof(Image), typeof(Scrollbar));
            var sbRt = sbGo.GetComponent<RectTransform>();
            sbRt.anchorMin = new Vector2(1f, 0f);
            sbRt.anchorMax = new Vector2(1f, 1f);
            sbRt.pivot = new Vector2(1f, 0.5f);
            sbRt.anchoredPosition = Vector2.zero;
            sbRt.sizeDelta = new Vector2(14f, 0f);

            var sbTrackImg = sbGo.GetComponent<Image>();
            sbTrackImg.sprite = null;
            sbTrackImg.color = new Color(1f, 1f, 1f, 0.22f);

            GameObject slideAreaGo = EnsureUiChild(sbGo.transform, "Sliding Area");
            var slideRt = slideAreaGo.GetComponent<RectTransform>();
            slideRt.anchorMin = Vector2.zero;
            slideRt.anchorMax = Vector2.one;
            slideRt.offsetMin = new Vector2(2f, 2f);
            slideRt.offsetMax = new Vector2(-2f, -2f);

            GameObject handleGo = EnsureUiChild(slideAreaGo.transform, "Handle", typeof(Image));
            var handleRt = handleGo.GetComponent<RectTransform>();
            handleRt.anchorMin = Vector2.zero;
            handleRt.anchorMax = Vector2.one;
            handleRt.offsetMin = Vector2.zero;
            handleRt.offsetMax = Vector2.zero;

            var handleImg = handleGo.GetComponent<Image>();
            handleImg.sprite = null;
            handleImg.color = Color.white;

            var scrollbar = sbGo.GetComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = handleImg;
            scrollbar.handleRect = handleRt;
            scrollbar.transition = Selectable.Transition.ColorTint;
            scrollbar.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(1.00f, 0.941f, 0.953f, 1f), // #FFF0F3
                pressedColor = new Color(1.00f, 0.863f, 0.886f, 1f),     // #FFDCE2
                selectedColor = Color.white,
                disabledColor = new Color(1f, 1f, 1f, 0.45f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };

            var scrollRect = scrollGo.GetComponent<ScrollRect>();
            scrollRect.viewport = vpRt;
            scrollRect.content = contentRt;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 36f;
            scrollRect.verticalScrollbar = scrollbar;
            scrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            scrollRect.verticalScrollbarSpacing = 0f;

            // 6. Crisp white Back button at card bottom
            Transform? backTr = savesTr.Find("Btn_Back");
            if (backTr == null) backTr = cardGo.transform.Find("Btn_Back");
            if (backTr != null)
            {
                backTr.SetParent(cardGo.transform, worldPositionStays: false);
                var bRt = backTr.GetComponent<RectTransform>();
                bRt.anchorMin = new Vector2(0.5f, 0.5f);
                bRt.anchorMax = new Vector2(0.5f, 0.5f);
                bRt.pivot = new Vector2(0.5f, 0.5f);
                bRt.anchoredPosition = new Vector2(0f, -310f);
                bRt.sizeDelta = new Vector2(260f, 56f);

                var bImg = backTr.GetComponent<Image>();
                if (bImg != null)
                {
                    bImg.sprite = null;
                    bImg.color = Color.white;
                }

                var backBtn = backTr.GetComponent<Button>();
                if (backBtn != null && menuCtrl != null)
                {
                    backBtn.transition = Selectable.Transition.ColorTint;
                    backBtn.colors = new ColorBlock
                    {
                        normalColor = Color.white,
                        highlightedColor = new Color(1.00f, 0.941f, 0.953f, 1f),
                        pressedColor = new Color(1.00f, 0.863f, 0.886f, 1f),
                        selectedColor = Color.white,
                        disabledColor = new Color(1f, 1f, 1f, 0.6f),
                        colorMultiplier = 1f,
                        fadeDuration = 0.08f
                    };
                    BindButton(backBtn, menuCtrl.OnBackClicked);
                }

                TMP_Text? lbl = backTr.GetComponentInChildren<TMP_Text>(includeInactive: true);
                if (lbl != null)
                {
                    lbl.text = "Назад";
                    lbl.fontSize = 28f;
                    lbl.fontStyle = FontStyles.Bold;
                    lbl.color = new Color(0.839f, 0.329f, 0.408f, 1f); // #D65468
                    if (roundedFont != null) lbl.font = roundedFont;
                }
            }

            // 7. Wire ScrollView references to MainMenuController2D
            if (menuCtrl != null)
            {
                var menuSo = new SerializedObject(menuCtrl);
                SetObjRef(menuSo, "savesScrollRect", scrollRect);
                SetObjRef(menuSo, "savesContent", contentRt);
                SetObjRef(menuSo, "savesMetaText", metaTmp);
                SetObjRef(menuSo, "savesTableFont", roundedFont);
                menuSo.ApplyModifiedProperties();
                EditorUtility.SetDirty(menuCtrl);
            }
        }

        private static GameObject EnsureUiChild(Transform parent, string name, params System.Type[] components)
        {
            Transform? existing = parent.Find(name);
            GameObject go;
            if (existing != null)
            {
                go = existing.gameObject;
            }
            else
            {
                go = new GameObject(name, typeof(RectTransform));
                Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
                go.transform.SetParent(parent, worldPositionStays: false);
            }

            for (int i = 0; i < components.Length; i++)
            {
                System.Type compType = components[i];
                if (compType == typeof(Image) || compType == typeof(TextMeshProUGUI))
                {
                    if (go.GetComponent<CanvasRenderer>() == null)
                    {
                        Undo.AddComponent<CanvasRenderer>(go);
                    }
                }

                if (go.GetComponent(compType) == null)
                {
                    Undo.AddComponent(go, compType);
                }
            }

            return go;
        }

        private static void CreateHeaderCell(
            Transform parent,
            string cellName,
            string text,
            float minX,
            float maxX,
            TextAlignmentOptions alignment,
            TMP_FontAsset? font)
        {
            GameObject go = EnsureUiChild(parent, cellName, typeof(TextMeshProUGUI));
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(minX, 0f);
            rt.anchorMax = new Vector2(maxX, 1f);
            rt.offsetMin = new Vector2(6f, 2f);
            rt.offsetMax = new Vector2(-6f, -2f);

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = 21f;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = alignment;
            tmp.color = Color.white;
            tmp.raycastTarget = false;
            if (font != null)
            {
                tmp.font = font;
            }
        }

        private static void SetSiblingIfExists(Transform? tr, int index)
        {
            if (tr != null)
            {
                tr.SetSiblingIndex(index);
            }
        }

        private static void LayoutFixedChoiceButton(
            Transform? btnTr,
            float bottomOffset,
            float topOffset,
            Color fillColor,
            Color hoverColor,
            Color pressedColor,
            Color borderColor,
            Color textColor,
            Sprite? borderSprite,
            Sprite? fillSprite = null)
        {
            if (btnTr == null)
            {
                return;
            }

            var rt = btnTr.GetComponent<RectTransform>();
            if (rt != null)
            {
                Undo.RecordObject(rt, $"Layout {btnTr.name}");
                rt.anchorMin = new Vector2(0.5f, 0f);
                rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(0f, bottomOffset);
                rt.sizeDelta = new Vector2(680f, topOffset - bottomOffset);
            }

            StyleDialogueChoiceButton(btnTr, fillColor, hoverColor, pressedColor, borderColor, textColor, borderSprite, fillSprite);

            Transform? labelTr = btnTr.Find("Label");
            if (labelTr != null)
            {
                var lrt = labelTr.GetComponent<RectTransform>();
                if (lrt != null)
                {
                    lrt.anchorMin = Vector2.zero;
                    lrt.anchorMax = Vector2.one;
                    lrt.offsetMin = new Vector2(24f, 6f);
                    lrt.offsetMax = new Vector2(-24f, -6f);
                }

                var lTmp = labelTr.GetComponent<TMP_Text>();
                if (lTmp != null)
                {
                    Undo.RecordObject(lTmp, $"Font {btnTr.name} Label");
                    lTmp.fontSize = 24f;
                    lTmp.fontStyle = FontStyles.Bold;
                    lTmp.enableAutoSizing = true;
                    lTmp.fontSizeMin = 18f;
                    lTmp.fontSizeMax = 24f;
                    lTmp.alignment = TextAlignmentOptions.Center;
                    lTmp.textWrappingMode = TextWrappingModes.Normal;
                    lTmp.color = textColor;
                }
            }

            // Subtle scale so wide choice buttons never poke outside the dialogue border
            UiButtonFeel2D? feel = btnTr.GetComponent<UiButtonFeel2D>();
            if (feel != null)
            {
                var feelSo = new SerializedObject(feel);
                SerializedProperty? hProp = feelSo.FindProperty("hoverScale");
                if (hProp != null) hProp.floatValue = 1.012f;
                SerializedProperty? pProp = feelSo.FindProperty("pressScale");
                if (pProp != null) pProp.floatValue = 0.99f;
                feelSo.ApplyModifiedProperties();
                EditorUtility.SetDirty(feel);
            }
        }

        /// <summary>
        /// Собирает аккуратную органичную карточку правил игры (RulesPanel) в едином стиле проекта:
        /// чёткая 9-slice рамка, светлая подложка для комфортного чтения, сбалансированные отступы и округлый шрифт.
        /// </summary>
        private static void BuildOrganicRulesPanel(
            GameObject canvasGo,
            Sprite? fillSprite,
            Sprite? borderSprite,
            TMP_FontAsset? roundedFont)
        {
            Transform? rulesTr = canvasGo.transform.Find("RulesPanel");
            if (rulesTr == null) return;

            var bgImg = rulesTr.GetComponent<Image>();
            if (bgImg != null)
            {
                Undo.RecordObject(bgImg, "Style RulesPanel Backdrop");
                bgImg.sprite = null;
                bgImg.type = Image.Type.Simple;
                bgImg.color = new Color(0.985f, 0.91f, 0.93f, 0.88f);
                bgImg.raycastTarget = true;
            }

            // Убираем устаревшую карточку EndingCard, если осталась от прежних сборок
            Transform? legacyCard = rulesTr.Find("EndingCard");
            if (legacyCard != null) Undo.DestroyObjectImmediate(legacyCard.gameObject);

            Color cardPink = new(0.925f, 0.431f, 0.498f, 0.98f);       // #EC6E7F
            Color bodyCream = new(1.00f, 0.976f, 0.969f, 0.96f);       // #FFF9F7
            Color whiteSoft = new(1.00f, 1.00f, 1.00f, 0.85f);
            Color bodyText = new(0.149f, 0.122f, 0.169f, 1.0f);        // #261F2B
            Color btnFill = new(0.839f, 0.329f, 0.408f, 1.0f);         // #D65468
            Color btnHover = new(0.769f, 0.259f, 0.341f, 1.0f);        // #C44257
            Color btnPress = new(0.682f, 0.204f, 0.282f, 1.0f);        // #AE3448
            Color shadowColor = new(0.20f, 0.12f, 0.16f, 0.18f);

            // 1. Центрированная розовая карточка 1140×740 с чёткой SDF-рамкой
            GameObject cardGo = EnsureUiChild(rulesTr, "RulesCard", typeof(Image));
            cardGo.transform.SetAsFirstSibling();
            var cardRt = cardGo.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.anchoredPosition = Vector2.zero;
            cardRt.sizeDelta = new Vector2(1140f, 740f);

            var cardImg = cardGo.GetComponent<Image>();
            cardImg.sprite = fillSprite;
            cardImg.type = fillSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            cardImg.pixelsPerUnitMultiplier = 1.0f;
            cardImg.color = cardPink;
            cardImg.raycastTarget = false;
            EnsureSoftShadow(cardGo, shadowColor);

            if (borderSprite != null)
            {
                EnsureBorderFrame(cardGo.transform, "BorderFrame", borderSprite, whiteSoft, Vector2.zero, Vector2.zero, 1.0f);
            }

            // 2. Заголовок «ПРАВИЛА ИГРЫ» (переносим существующий TitleText внутрь RulesCard)
            Transform? titleTr = rulesTr.Find("TitleText");
            if (titleTr == null) titleTr = cardGo.transform.Find("TitleText");
            GameObject titleGo = titleTr != null ? titleTr.gameObject : EnsureUiChild(cardGo.transform, "TitleText", typeof(TextMeshProUGUI));
            if (titleGo.transform.parent != cardGo.transform) titleGo.transform.SetParent(cardGo.transform, worldPositionStays: false);

            var tRt = titleGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0.5f, 0.5f);
            tRt.anchorMax = new Vector2(0.5f, 0.5f);
            tRt.pivot = new Vector2(0.5f, 0.5f);
            tRt.anchoredPosition = new Vector2(0f, 314f);
            tRt.sizeDelta = new Vector2(1020f, 54f);

            var tTmp = titleGo.GetComponent<TMP_Text>();
            if (tTmp != null)
            {
                Undo.RecordObject(tTmp, "Style RulesPanel TitleText");
                tTmp.text = "ПРАВИЛА ИГРЫ";
                tTmp.fontSize = 36f;
                tTmp.enableAutoSizing = false;
                tTmp.fontStyle = FontStyles.Bold;
                tTmp.alignment = TextAlignmentOptions.Center;
                tTmp.color = Color.white;
                tTmp.raycastTarget = false;
                if (roundedFont != null)
                {
                    tTmp.font = roundedFont;
                    if (roundedFont.material != null) tTmp.fontSharedMaterial = roundedFont.material;
                }
                EditorUtility.SetDirty(tTmp);
            }

            // 3. Декоративный разделитель под заголовком
            GameObject divGo = EnsureUiChild(cardGo.transform, "RulesDivider", typeof(Image));
            var divRt = divGo.GetComponent<RectTransform>();
            divRt.anchorMin = new Vector2(0.5f, 0.5f);
            divRt.anchorMax = new Vector2(0.5f, 0.5f);
            divRt.pivot = new Vector2(0.5f, 0.5f);
            divRt.anchoredPosition = new Vector2(0f, 276f);
            divRt.sizeDelta = new Vector2(980f, 3f);

            var divImg = divGo.GetComponent<Image>();
            divImg.sprite = null;
            divImg.color = new Color(1f, 1f, 1f, 0.45f);
            divImg.raycastTarget = false;

            // 4. Светлая подложка для удобного чтения текста без перегруза
            GameObject bodyBoxGo = EnsureUiChild(cardGo.transform, "RulesBodyBox", typeof(Image));
            var bodyBoxRt = bodyBoxGo.GetComponent<RectTransform>();
            bodyBoxRt.anchorMin = new Vector2(0.5f, 0.5f);
            bodyBoxRt.anchorMax = new Vector2(0.5f, 0.5f);
            bodyBoxRt.pivot = new Vector2(0.5f, 0.5f);
            bodyBoxRt.anchoredPosition = new Vector2(0f, 12f);
            bodyBoxRt.sizeDelta = new Vector2(1020f, 494f);

            var bodyBoxImg = bodyBoxGo.GetComponent<Image>();
            bodyBoxImg.sprite = fillSprite;
            bodyBoxImg.type = fillSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            bodyBoxImg.pixelsPerUnitMultiplier = 1.0f;
            bodyBoxImg.color = bodyCream;
            bodyBoxImg.raycastTarget = false;

            // 5. Структурированный текст правил с ровными отступами и автосайзом
            GameObject bodyTextGo = EnsureUiChild(bodyBoxGo.transform, "RulesBodyText", typeof(TextMeshProUGUI));
            var btRt = bodyTextGo.GetComponent<RectTransform>();
            btRt.anchorMin = Vector2.zero;
            btRt.anchorMax = Vector2.one;
            btRt.offsetMin = new Vector2(44f, 24f);
            btRt.offsetMax = new Vector2(-44f, -24f);

            var btTmp = bodyTextGo.GetComponent<TMP_Text>();
            if (btTmp != null)
            {
                Undo.RecordObject(btTmp, "Style RulesBodyText");
                btTmp.richText = true;
                btTmp.text =
                    "<color=#D64568><b>Цель игры</b></color>\n" +
                    "• Найди и верни всех 4 Чубиков (Плоб, Блим, Нано, Дап) на серый подиум регистрации.\n" +
                    "• В каждой новой игре Чубики и бабочка (часто на цветочках Дапа!) появляются в случайных местах.\n\n" +
                    "<color=#D64568><b>Управление</b></color>\n" +
                    "• <b>WASD / стрелки</b> - ходьба и стрелки в ритм-игре Блима.\n" +
                    "• <b>[Shift]</b> - разгон (удерживай, чтобы бежать быстрее).\n" +
                    "• <b>[E]</b> - поговорить, поймать бабочку или опустить холм Дапа.\n" +
                    "• <b>↑/↓ и Enter</b> - листать и выбирать ответы в диалоге.\n" +
                    "• <b>[Пробел]</b> - далее в диалоге / пропустить интро.   <b>[M]</b> - звук.   <b>[Esc]</b> - пауза.\n\n" +
                    "<color=#D64568><b>Настроение и концовки</b></color>\n" +
                    "• Следи за цветной шкалой настроения справа сверху - от выбора ответов меняется реакция Чубиков.\n" +
                    "• Если обидишь героя - он уйдёт. Концовка зависит от состава (4/4, 3/4, 2/4, 1/4 или 0/4).\n" +
                    "• Рекорды сохраняются автоматически в SQLite (до 100 лучших попыток).";
                btTmp.fontSize = 24f;
                btTmp.enableAutoSizing = true;
                btTmp.fontSizeMin = 19f;
                btTmp.fontSizeMax = 24f;
                btTmp.lineSpacing = 12f;
                btTmp.paragraphSpacing = 10f;
                btTmp.alignment = TextAlignmentOptions.TopLeft;
                btTmp.textWrappingMode = TextWrappingModes.Normal;
                btTmp.color = bodyText;
                btTmp.raycastTarget = false;
                if (roundedFont != null)
                {
                    btTmp.font = roundedFont;
                    if (roundedFont.material != null) btTmp.fontSharedMaterial = roundedFont.material;
                }
                EditorUtility.SetDirty(btTmp);
            }

            // 6. Кнопка «Назад» аккуратно снизу карточки (зазор 29px от текстового блока)
            Transform? backTr = rulesTr.Find("Btn_Back");
            if (backTr == null) backTr = cardGo.transform.Find("Btn_Back");
            if (backTr != null)
            {
                if (backTr.parent != cardGo.transform) backTr.SetParent(cardGo.transform, worldPositionStays: false);
                var bRt = backTr.GetComponent<RectTransform>();
                bRt.anchorMin = new Vector2(0.5f, 0.5f);
                bRt.anchorMax = new Vector2(0.5f, 0.5f);
                bRt.pivot = new Vector2(0.5f, 0.5f);
                bRt.anchoredPosition = new Vector2(0f, -296f);
                bRt.sizeDelta = new Vector2(280f, 64f);

                StyleDialogueChoiceButton(backTr, btnFill, btnHover, btnPress, whiteSoft, Color.white, borderSprite, fillSprite);

                TMP_Text? lbl = backTr.GetComponentInChildren<TMP_Text>(includeInactive: true);
                if (lbl != null)
                {
                    Undo.RecordObject(lbl, "Style RulesPanel Back Button");
                    lbl.text = "Назад";
                    lbl.fontSize = 26f;
                    lbl.enableAutoSizing = false;
                    lbl.fontStyle = FontStyles.Bold;
                    lbl.alignment = TextAlignmentOptions.Center;
                    lbl.color = Color.white;
                    if (roundedFont != null)
                    {
                        lbl.font = roundedFont;
                        if (roundedFont.material != null) lbl.fontSharedMaterial = roundedFont.material;
                    }
                    EditorUtility.SetDirty(lbl);
                }
            }

            // Гарантированный порядок слоёв внутри RulesCard
            SetSiblingIfExists(cardGo.transform.Find("BorderFrame"), 0);
            SetSiblingIfExists(cardGo.transform.Find("TitleText"), 1);
            SetSiblingIfExists(cardGo.transform.Find("RulesDivider"), 2);
            SetSiblingIfExists(cardGo.transform.Find("RulesBodyBox"), 3);
            SetSiblingIfExists(cardGo.transform.Find("Btn_Back"), 4);
        }

        /// <summary>
        /// Собирает аккуратную органичную карточку предтуториала (TutorialPanel) в едином стиле с RulesPanel:
        /// кратко объясняет управление и ориентиры на мини-карте при старте новой игры.
        /// </summary>
        private static void BuildOrganicTutorialPanel(
            GameObject canvasGo,
            Sprite? fillSprite,
            Sprite? borderSprite,
            TMP_FontAsset? roundedFont)
        {
            GameObject tutGo = EnsureUiChild(canvasGo.transform, "TutorialPanel", typeof(Image));
            var rootRt = tutGo.GetComponent<RectTransform>();
            rootRt.anchorMin = Vector2.zero;
            rootRt.anchorMax = Vector2.one;
            rootRt.offsetMin = Vector2.zero;
            rootRt.offsetMax = Vector2.zero;

            var bgImg = tutGo.GetComponent<Image>();
            bgImg.sprite = null;
            bgImg.type = Image.Type.Simple;
            bgImg.color = new Color(0.985f, 0.91f, 0.93f, 0.88f);
            bgImg.raycastTarget = true;
            EnsurePanelTransition(tutGo);

            Color cardPink = new(0.925f, 0.431f, 0.498f, 0.98f);
            Color bodyCream = new(1.00f, 0.976f, 0.969f, 0.96f);
            Color whiteSoft = new(1.00f, 1.00f, 1.00f, 0.85f);
            Color bodyText = new(0.149f, 0.122f, 0.169f, 1.0f);
            Color btnFill = new(0.839f, 0.329f, 0.408f, 1.0f);
            Color btnHover = new(0.769f, 0.259f, 0.341f, 1.0f);
            Color btnPress = new(0.682f, 0.204f, 0.282f, 1.0f);
            Color shadowColor = new(0.20f, 0.12f, 0.16f, 0.18f);

            GameObject cardGo = EnsureUiChild(tutGo.transform, "TutorialCard", typeof(Image));
            var cardRt = cardGo.GetComponent<RectTransform>();
            cardRt.anchorMin = new Vector2(0.5f, 0.5f);
            cardRt.anchorMax = new Vector2(0.5f, 0.5f);
            cardRt.pivot = new Vector2(0.5f, 0.5f);
            cardRt.anchoredPosition = Vector2.zero;
            cardRt.sizeDelta = new Vector2(1060f, 640f);

            var cardImg = cardGo.GetComponent<Image>();
            cardImg.sprite = fillSprite;
            cardImg.type = fillSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            cardImg.pixelsPerUnitMultiplier = 1.0f;
            cardImg.color = cardPink;
            cardImg.raycastTarget = false;
            EnsureSoftShadow(cardGo, shadowColor);
            if (borderSprite != null)
                EnsureBorderFrame(cardGo.transform, "BorderFrame", borderSprite, whiteSoft, Vector2.zero, Vector2.zero, 1.0f);

            GameObject titleGo = EnsureUiChild(cardGo.transform, "TitleText", typeof(TextMeshProUGUI));
            var tRt = titleGo.GetComponent<RectTransform>();
            tRt.anchorMin = new Vector2(0.5f, 0.5f); tRt.anchorMax = new Vector2(0.5f, 0.5f);
            tRt.pivot = new Vector2(0.5f, 0.5f);
            tRt.anchoredPosition = new Vector2(0f, 260f);
            tRt.sizeDelta = new Vector2(960f, 54f);
            var tTmp = titleGo.GetComponent<TMP_Text>();
            tTmp.text = "КАК ИГРАТЬ";
            tTmp.fontSize = 36f;
            tTmp.fontStyle = FontStyles.Bold;
            tTmp.alignment = TextAlignmentOptions.Center;
            tTmp.color = Color.white;
            tTmp.raycastTarget = false;
            if (roundedFont != null) { tTmp.font = roundedFont; if (roundedFont.material != null) tTmp.fontSharedMaterial = roundedFont.material; }

            GameObject divGo = EnsureUiChild(cardGo.transform, "TutorialDivider", typeof(Image));
            var divRt = divGo.GetComponent<RectTransform>();
            divRt.anchorMin = new Vector2(0.5f, 0.5f); divRt.anchorMax = new Vector2(0.5f, 0.5f);
            divRt.pivot = new Vector2(0.5f, 0.5f);
            divRt.anchoredPosition = new Vector2(0f, 222f);
            divRt.sizeDelta = new Vector2(900f, 3f);
            var divImg = divGo.GetComponent<Image>();
            divImg.sprite = null;
            divImg.color = new Color(1f, 1f, 1f, 0.45f);
            divImg.raycastTarget = false;

            GameObject bodyBoxGo = EnsureUiChild(cardGo.transform, "TutorialBodyBox", typeof(Image));
            var bbRt = bodyBoxGo.GetComponent<RectTransform>();
            bbRt.anchorMin = new Vector2(0.5f, 0.5f); bbRt.anchorMax = new Vector2(0.5f, 0.5f);
            bbRt.pivot = new Vector2(0.5f, 0.5f);
            bbRt.anchoredPosition = new Vector2(0f, 18f);
            bbRt.sizeDelta = new Vector2(940f, 370f);
            var bbImg = bodyBoxGo.GetComponent<Image>();
            bbImg.sprite = fillSprite;
            bbImg.type = fillSprite != null ? Image.Type.Sliced : Image.Type.Simple;
            bbImg.pixelsPerUnitMultiplier = 1.0f;
            bbImg.color = bodyCream;
            bbImg.raycastTarget = false;

            GameObject bodyTextGo = EnsureUiChild(bodyBoxGo.transform, "TutorialBodyText", typeof(TextMeshProUGUI));
            var btRt = bodyTextGo.GetComponent<RectTransform>();
            btRt.anchorMin = Vector2.zero; btRt.anchorMax = Vector2.one;
            btRt.offsetMin = new Vector2(44f, 24f); btRt.offsetMax = new Vector2(-44f, -24f);
            var btTmp = bodyTextGo.GetComponent<TMP_Text>();
            btTmp.richText = true;
            btTmp.text = StoryController.GetTutorialBodyRichText();
            btTmp.fontSize = 25f;
            btTmp.enableAutoSizing = true;
            btTmp.fontSizeMin = 20f;
            btTmp.fontSizeMax = 25f;
            btTmp.lineSpacing = 12f;
            btTmp.paragraphSpacing = 10f;
            btTmp.alignment = TextAlignmentOptions.MidlineLeft;
            btTmp.textWrappingMode = TextWrappingModes.Normal;
            btTmp.color = bodyText;
            btTmp.raycastTarget = false;
            if (roundedFont != null) { btTmp.font = roundedFont; if (roundedFont.material != null) btTmp.fontSharedMaterial = roundedFont.material; }

            Button startBtn = EnsureButton("Btn_StartTutorial", cardGo.transform, "Понятно, поехали!", new Vector2(0f, -238f));
            var sRt = startBtn.GetComponent<RectTransform>();
            sRt.anchorMin = new Vector2(0.5f, 0.5f); sRt.anchorMax = new Vector2(0.5f, 0.5f);
            sRt.pivot = new Vector2(0.5f, 0.5f);
            sRt.anchoredPosition = new Vector2(0f, -238f);
            sRt.sizeDelta = new Vector2(360f, 66f);
            StyleDialogueChoiceButton(startBtn.transform, btnFill, btnHover, btnPress, whiteSoft, Color.white, borderSprite, fillSprite);
            if (startBtn.GetComponent<UiButtonFeel2D>() == null) Undo.AddComponent<UiButtonFeel2D>(startBtn.gameObject);

            TMP_Text? lbl = startBtn.GetComponentInChildren<TMP_Text>(includeInactive: true);
            if (lbl != null)
            {
                lbl.text = "Понятно, поехали!";
                lbl.fontSize = 26f;
                lbl.enableAutoSizing = false;
                lbl.fontStyle = FontStyles.Bold;
                lbl.alignment = TextAlignmentOptions.Center;
                lbl.color = Color.white;
                if (roundedFont != null) { lbl.font = roundedFont; if (roundedFont.material != null) lbl.fontSharedMaterial = roundedFont.material; }
            }

            SetSiblingIfExists(cardGo.transform.Find("BorderFrame"), 0);
            SetSiblingIfExists(cardGo.transform.Find("TitleText"), 1);
            SetSiblingIfExists(cardGo.transform.Find("TutorialDivider"), 2);
            SetSiblingIfExists(cardGo.transform.Find("TutorialBodyBox"), 3);
            SetSiblingIfExists(cardGo.transform.Find("Btn_StartTutorial"), 4);

            GameObject? gmObj = GameObject.Find("GameManager");
            StoryController? sc = gmObj != null ? gmObj.GetComponent<StoryController>() : null;
            if (sc != null)
            {
                var scSo = new SerializedObject(sc);
                SetObjRef(scSo, "tutorialPanel", tutGo);
                SetObjRef(scSo, "tutorialStartButton", startBtn);
                scSo.ApplyModifiedProperties();
                EditorUtility.SetDirty(sc);
            }

            tutGo.SetActive(false);
        }

        private static void EnlargeSecondaryPanelFonts(Transform canvasRoot)
        {

            Transform? savesPanel = canvasRoot.Find("SavesPanel");
            if (savesPanel != null)
            {
                foreach (TMP_Text tmp in savesPanel.GetComponentsInChildren<TMP_Text>(includeInactive: true))
                {
                    if (tmp != null && tmp.transform.parent != null && tmp.transform.parent.GetComponent<Button>() == null && tmp.fontSize < 27f)
                    {
                        Undo.RecordObject(tmp, "Enlarge SavesPanel font");
                        tmp.fontSize = 27f;
                    }
                }
            }

            string[] endingPanels = { "VictoryPanel", "DefeatPanel" };
            for (int i = 0; i < endingPanels.Length; i++)
            {
                Transform? p = canvasRoot.Find(endingPanels[i]);
                if (p == null) continue;

                Transform? titleTr = p.Find("TitleText");
                if (titleTr != null)
                {
                    var tmp = titleTr.GetComponent<TMP_Text>();
                    if (tmp != null)
                    {
                        Undo.RecordObject(tmp, "Enlarge Ending Title");
                        tmp.fontSize = 44f;
                        tmp.fontStyle = FontStyles.Bold;
                    }
                }

                Transform? statsTr = p.Find("VictoryStatsText");
                if (statsTr == null) statsTr = p.Find("DefeatReasonText");
                if (statsTr != null)
                {
                    var tmp = statsTr.GetComponent<TMP_Text>();
                    if (tmp != null)
                    {
                        Undo.RecordObject(tmp, "Enlarge Ending Stats");
                        tmp.fontSize = 28f;
                    }
                }
            }

            string[] menuPanels = { "DifficultySelectPanel", "PauseMenuPanel", "VictoryPanel", "DefeatPanel", "SavesPanel" };
            for (int i = 0; i < menuPanels.Length; i++)
            {
                Transform? panel = canvasRoot.Find(menuPanels[i]);
                if (panel == null) continue;

                Button[] btns = panel.GetComponentsInChildren<Button>(includeInactive: true);
                for (int j = 0; j < btns.Length; j++)
                {
                    TMP_Text? lbl = btns[j].GetComponentInChildren<TMP_Text>(includeInactive: true);
                    if (lbl != null && lbl.fontSize < 28f)
                    {
                        Undo.RecordObject(lbl, "Enlarge Menu Button font");
                        lbl.fontSize = 28f;
                        lbl.fontStyle = FontStyles.Bold;
                    }
                }
            }
        }

        private static void ConfigureChubikAnimator(
            Transform? npcTr,
            string sadPath,
            string happyPath,
            string? blinkPath,
            float breatheSpeed,
            float breatheAmount,
            float minBlink,
            float maxBlink)
        {
            if (npcTr == null)
            {
                return;
            }

            ChubikAnimator2D? anim = npcTr.GetComponent<ChubikAnimator2D>();
            if (anim == null)
            {
                anim = Undo.AddComponent<ChubikAnimator2D>(npcTr.gameObject);
            }

            Sprite? sadSprite = LoadFirstSpriteAtPath(sadPath);
            Sprite? happySprite = LoadFirstSpriteAtPath(happyPath);
            Sprite? blinkSprite = !string.IsNullOrEmpty(blinkPath) ? LoadFirstSpriteAtPath(blinkPath) : null;

            // В геймплее Чубик изначально грустный (sad-спрайт)
            SpriteRenderer? sr = npcTr.GetComponent<SpriteRenderer>();
            if (sr != null && sadSprite != null)
            {
                Undo.RecordObject(sr, "Set Sad Chubik Sprite");
                sr.sprite = sadSprite;
                EditorUtility.SetDirty(sr);
            }

            var so = new SerializedObject(anim);
            SetObjRef(so, "sadSprite", sadSprite);
            SetObjRef(so, "happySprite", happySprite);
            if (blinkSprite != null)
            {
                SetObjRef(so, "blinkSprite", blinkSprite);
            }

            SerializedProperty? speedProp = so.FindProperty("breatheSpeed");
            if (speedProp != null) speedProp.floatValue = breatheSpeed;
            SerializedProperty? amtProp = so.FindProperty("breatheAmount");
            if (amtProp != null) amtProp.floatValue = breatheAmount;
            SerializedProperty? minProp = so.FindProperty("minBlinkInterval");
            if (minProp != null) minProp.floatValue = minBlink;
            SerializedProperty? maxProp = so.FindProperty("maxBlinkInterval");
            if (maxProp != null) maxProp.floatValue = maxBlink;

            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(anim);
        }

        /// <summary>
        /// Подгоняет BoxCollider2D строго по непрозрачным граням спрайта с небольшим сужением,
        /// чтобы игрок не упирался в прозрачные поля и удобно подходил к Чубикам.
        /// </summary>
        private static void FitTightCharacterCollider(GameObject? go, float shrinkX, float shrinkY, float bottomBias)
        {
            if (go == null) return;
            SpriteRenderer? sr = go.GetComponent<SpriteRenderer>();
            if (sr == null || sr.sprite == null) return;

            BoxCollider2D? solidCol = go.GetComponent<BoxCollider2D>();
            if (solidCol == null) solidCol = Undo.AddComponent<BoxCollider2D>(go);
            solidCol.isTrigger = false;

            Sprite sp = sr.sprite;
            Bounds tight = sp.bounds;
            string assetPath = AssetDatabase.GetAssetPath(sp);

            if (!string.IsNullOrEmpty(assetPath) && File.Exists(assetPath) && sp.texture != null && sp.texture.width > 0 && sp.texture.height > 0)
            {
                Texture2D tempTex = new(2, 2, TextureFormat.RGBA32, mipChain: false);
                try
                {
                    if (ImageConversion.LoadImage(tempTex, File.ReadAllBytes(assetPath)))
                    {
                        float sx = tempTex.width / (float)sp.texture.width;
                        float sy = tempTex.height / (float)sp.texture.height;
                        Rect tr = sp.textureRect;
                        int x0 = Mathf.Clamp(Mathf.FloorToInt(tr.xMin * sx), 0, tempTex.width - 1);
                        int x1 = Mathf.Clamp(Mathf.CeilToInt(tr.xMax * sx) - 1, x0, tempTex.width - 1);
                        int y0 = Mathf.Clamp(Mathf.FloorToInt(tr.yMin * sy), 0, tempTex.height - 1);
                        int y1 = Mathf.Clamp(Mathf.CeilToInt(tr.yMax * sy) - 1, y0, tempTex.height - 1);

                        Color32[] pixels = tempTex.GetPixels32();
                        int w = tempTex.width;
                        int minX = x1, maxX = x0, minY = y1, maxY = y0;
                        bool found = false;

                        for (int y = y0; y <= y1; y++)
                        {
                            int row = y * w;
                            for (int x = x0; x <= x1; x++)
                            {
                                if (pixels[row + x].a <= 38) continue;
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                                if (y < minY) minY = y;
                                if (y > maxY) maxY = y;
                                found = true;
                            }
                        }

                        if (found && x1 > x0 && y1 > y0)
                        {
                            float spanX = (x1 - x0 + 1);
                            float spanY = (y1 - y0 + 1);
                            float normMinX = (minX - x0) / spanX;
                            float normMaxX = (maxX - x0 + 1) / spanX;
                            float normMinY = (minY - y0) / spanY;
                            float normMaxY = (maxY - y0 + 1) / spanY;

                            Vector3 bMin = sp.bounds.min;
                            Vector3 bSize = sp.bounds.size;
                            Vector2 cMin = new(bMin.x + bSize.x * normMinX, bMin.y + bSize.y * normMinY);
                            Vector2 cMax = new(bMin.x + bSize.x * normMaxX, bMin.y + bSize.y * normMaxY);
                            tight = new Bounds((cMin + cMax) * 0.5f, new Vector3(cMax.x - cMin.x, cMax.y - cMin.y, 0f));
                        }
                    }
                }
                finally
                {
                    Object.DestroyImmediate(tempTex);
                }
            }

            Vector2 finalSize = new(Mathf.Max(0.1f, tight.size.x * shrinkX), Mathf.Max(0.1f, tight.size.y * shrinkY));
            Vector2 finalOffset = new(tight.center.x, tight.center.y - tight.size.y * bottomBias);

            Undo.RecordObject(solidCol, $"Fit Tight Collider on {go.name}");
            solidCol.size = finalSize;
            solidCol.offset = finalOffset;
            EditorUtility.SetDirty(solidCol);

            CircleCollider2D? triggerCol = go.GetComponent<CircleCollider2D>();
            if (triggerCol != null && triggerCol.isTrigger)
            {
                Undo.RecordObject(triggerCol, $"Align Trigger Offset on {go.name}");
                triggerCol.offset = finalOffset;
                EditorUtility.SetDirty(triggerCol);
            }
        }

        private static void EnsurePanelTransition(GameObject panelGo)
        {
            if (panelGo.GetComponent<CanvasGroup>() == null)
            {
                Undo.AddComponent<CanvasGroup>(panelGo);
            }

            if (panelGo.GetComponent<UiPanelTransition2D>() == null)
            {
                Undo.AddComponent<UiPanelTransition2D>(panelGo);
            }
        }

        private static void EnsureBorderFrame(
            Transform parent,
            string frameName,
            Sprite borderSprite,
            Color borderColor,
            Vector2 offsetMin,
            Vector2 offsetMax,
            float pixelsPerUnitMultiplier = 2.5f)
        {
            Transform? frameTr = parent.Find(frameName);
            GameObject frameGo = frameTr != null
                ? frameTr.gameObject
                : new GameObject(frameName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));

            if (frameTr == null)
            {
                Undo.RegisterCreatedObjectUndo(frameGo, $"Create {frameName}");
                frameGo.transform.SetParent(parent, worldPositionStays: false);
            }

            var rt = frameGo.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = offsetMin;
                rt.offsetMax = offsetMax;
            }

            var img = frameGo.GetComponent<Image>();
            if (img != null)
            {
                img.sprite = borderSprite;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = pixelsPerUnitMultiplier;
                img.color = borderColor;
                img.raycastTarget = false;
            }

            // Keep border behind interactive buttons and text so nothing gets occluded.
            frameGo.transform.SetAsFirstSibling();
        }

        private static void EnsureSoftShadow(GameObject go, Color shadowColor)
        {
            Shadow? shadow = go.GetComponent<Shadow>();
            if (shadow == null)
            {
                shadow = Undo.AddComponent<Shadow>(go);
            }

            shadow.effectDistance = new Vector2(0f, -4f);
            shadow.effectColor = shadowColor;
            shadow.useGraphicAlpha = true;
        }

        private static void StyleDialogueChoiceButton(
            Transform? btnTr,
            Color fillColor,
            Color hoverColor,
            Color pressedColor,
            Color borderColor,
            Color textColor,
            Sprite? borderSprite,
            Sprite? fillSprite = null)
        {
            if (btnTr == null)
            {
                return;
            }

            var img = btnTr.GetComponent<Image>();
            if (img != null)
            {
                Undo.RecordObject(img, $"Style {btnTr.name}");
                img.sprite = fillSprite;
                img.type = fillSprite != null ? Image.Type.Sliced : Image.Type.Simple;
                img.pixelsPerUnitMultiplier = 1.0f;
                img.color = Color.white;
            }

            var btn = btnTr.GetComponent<Button>();
            if (btn != null)
            {
                Undo.RecordObject(btn, $"Style {btnTr.name} ColorBlock");
                btn.transition = Selectable.Transition.ColorTint;
                btn.colors = new ColorBlock
                {
                    normalColor = fillColor,
                    highlightedColor = hoverColor,
                    pressedColor = pressedColor,
                    selectedColor = hoverColor,
                    disabledColor = new Color(0.88f, 0.85f, 0.86f, 0.7f),
                    colorMultiplier = 1f,
                    fadeDuration = 0.08f
                };
            }

            if (borderSprite != null)
            {
                EnsureBorderFrame(btnTr, "BorderFrame", borderSprite, borderColor, Vector2.zero, Vector2.zero, 1.0f);
            }

            SetTmpColor(btnTr.Find("Label"), textColor);
        }

        private static void EnsureHudBackdrop(
            Transform? panelTr,
            Color fillColor,
            Color borderColor,
            Sprite borderSprite,
            Color shadowColor)
        {
            if (panelTr == null)
            {
                return;
            }

            Transform? bgTr = panelTr.Find("HudBackdrop");
            GameObject bgGo = bgTr != null
                ? bgTr.gameObject
                : new GameObject("HudBackdrop", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));

            if (bgTr == null)
            {
                Undo.RegisterCreatedObjectUndo(bgGo, $"Create HudBackdrop on {panelTr.name}");
                bgGo.transform.SetParent(panelTr, worldPositionStays: false);
            }

            bgGo.transform.SetAsFirstSibling();

            var rt = bgGo.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            var img = bgGo.GetComponent<Image>();
            if (img != null)
            {
                img.sprite = null;
                img.color = fillColor;
                img.raycastTarget = false;
            }

            EnsureSoftShadow(bgGo, shadowColor);
            EnsureBorderFrame(bgGo.transform, "BorderFrame", borderSprite, borderColor, Vector2.zero, Vector2.zero, 4.5f);
        }

        private static void SetNpcReturnSpeed(GameObject npcRoot, string objectName, float speed)
        {
            Transform? tr = npcRoot.transform.Find(objectName);
            ChubikNPC2D? npc = tr != null ? tr.GetComponent<ChubikNPC2D>() : null;
            if (npc == null) return;
            var so = new SerializedObject(npc);
            SerializedProperty? prop = so.FindProperty("returnSpeed");
            if (prop != null) prop.floatValue = speed;
            so.ApplyModifiedProperties();
            EditorUtility.SetDirty(npc);
        }

        private static void SetNpcCompletedReaction(GameObject npcRoot, string objectName, string reaction)
        {
            Transform? tr = npcRoot.transform.Find(objectName);
            if (tr == null)
            {
                Debug.LogWarning($"[ChubikiSetup] Не найден NPC {objectName} в ChubiksWorld.");
                return;
            }

            ChubikNPC2D? npc = tr.GetComponent<ChubikNPC2D>();
            if (npc == null)
            {
                Debug.LogWarning($"[ChubikiSetup] На {objectName} отсутствует компонент ChubikNPC2D.");
                return;
            }

            var so = new SerializedObject(npc);
            SerializedProperty? prop = so.FindProperty("completedReaction");
            if (prop != null)
            {
                prop.stringValue = reaction;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(npc);
            }
        }

        private static void SetObjRef(SerializedObject so, string propName, Object? value)
        {
            SerializedProperty? prop = so.FindProperty(propName);
            if (prop is not null && value is not null)
            {
                prop.objectReferenceValue = value;
            }
        }

        private static TMP_Text CreateTmpText(string name, Transform parent, string text, float fontSize, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
            go.transform.SetParent(parent, worldPositionStays: false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            var tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.black;
            return tmp;
        }

        private static Button EnsureButton(string name, Transform parent, string label, Vector2 anchoredPos)
        {
            Transform? existing = parent.Find(name);
            if (existing is not null && existing.GetComponent<Button>() is Button existingBtn)
            {
                return existingBtn;
            }

            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
            go.transform.SetParent(parent, worldPositionStays: false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(240, 52);

            var img = go.GetComponent<Image>();
            img.color = new Color(0.92f, 0.94f, 0.98f, 1f);

            CreateTmpText("Label", go.transform, label, 26, Vector2.zero, new Vector2(220, 44));
            return go.GetComponent<Button>();
        }

        private static GameObject EnsureOverlayPanel(string name, Transform canvasTransform, string titleText)
        {
            Transform? existing = canvasTransform.Find(name);
            if (existing is not null)
            {
                return existing.gameObject;
            }

            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
            go.transform.SetParent(canvasTransform, worldPositionStays: false);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            var img = go.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.96f);

            CreateTmpText("TitleText", go.transform, titleText, 26, new Vector2(0, 120), new Vector2(720, 220));
            return go;
        }

        private static void BindButton(Button btn, UnityEngine.Events.UnityAction action)
        {
            while (btn.onClick.GetPersistentEventCount() > 0)
            {
                UnityEventTools.RemovePersistentListener(btn.onClick, 0);
            }

            UnityEventTools.AddPersistentListener(btn.onClick, action);
        }
    }
}
#endif

