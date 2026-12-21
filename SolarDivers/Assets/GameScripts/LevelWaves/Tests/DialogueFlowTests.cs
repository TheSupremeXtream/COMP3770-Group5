#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

/// <summary>
/// The story flow with Ronit's dialogue: TitleScreen -> Intro -> Level -> Debriefing. In the level, each wave's
/// dialogue plays once after the wave ends and holds the next wave until its last line; wave 3 leads straight into the
/// boss; the "After Wave 3" lines play after the boss, and Debriefing loads only after the last of them. Restarting
/// (R) during a dialogue clears it and starts the level fresh. The name typed on the TitleScreen (Johnson if left blank)
/// is used in every dialogue, and the HUD's controls bar is hidden while a dialogue is open. Enemies are removed by the test to keep runs short, and
/// each line is clicked through. Ronit's dialogue types live in Assembly-CSharp (not referenceable from this test
/// assembly), so they are reached by name.
/// </summary>
public class DialogueFlowTests
{
    private const string Level = "LevelWaves_Demo_Integrated";
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    // Dialogue expected after each wave of the level (null = none), from Ronit's Story Script.
    private static readonly string[] AfterWave = { "TutorialWave1", "TutorialWave2", null, "TutorialWave3 1" };

    private readonly Dictionary<string, int> starts = new Dictionary<string, int>();
    private string lastSequence;

    private static Type DialogueType(string name) => Type.GetType("GameFlow.Dialogue." + name + ", Assembly-CSharp");

    private static object Get(object target, string member)
    {
        Type type = target as Type ?? target.GetType();
        object instance = target is Type ? null : target;
        for (; type != null; type = type.BaseType)
        {
            PropertyInfo p = type.GetProperty(member, Any);
            if (p != null) return p.GetValue(instance);
            FieldInfo f = type.GetField(member, Any);
            if (f != null) return f.GetValue(instance);
        }
        throw new MissingMemberException(target.ToString(), member);
    }

    private static Component Manager => Get(DialogueType("DialogueManager"), "Instance") as Component is Component c && c ? c : null;
    private static bool DialogueActive => Manager != null && (bool)Get(Manager, "IsDialogueActive");
    private static string Sequence => DialogueActive && Get(Manager, "_activeSequence") is Object s && s ? s.name : null;
    private static string Speaker => (string)Get((Component)Get(Manager, "speakerNameText"), "text");
    private static string Body => (string)Get((Component)Get(Manager, "dialogueBodyText"), "text");
    private static bool PanelShown => Manager != null && Get(Manager, "dialoguePanel") is GameObject g && g && g.activeInHierarchy;
    private static string ActiveScene => SceneManager.GetActiveScene().name;
    private static void Click() => Manager.GetType().GetMethod("AdvanceOrComplete").Invoke(Manager, null);

    // Every scene load during a test, in order (to check a scene loads exactly once).
    private readonly List<string> sceneLoads = new List<string>();
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => sceneLoads.Add(scene.name);

    [SetUp]
    public void SetUp()
    {
        starts.Clear();
        lastSequence = null;
        sceneLoads.Clear();
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        // GameSession and the fader persist between scenes (DontDestroyOnLoad); start each test without leftovers.
        foreach (string name in new[] { "GameSession", "SceneTransitionFader", "DialogueManager" })
        {
            foreach (Object o in Object.FindObjectsByType(DialogueType(name), FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Object.Destroy(((Component)o).transform.root.gameObject);
            }
        }
        Time.timeScale = 1f;
    }

    // Leaves only an empty scene loaded (and no persistent dialogue objects), so later tests see none of these scenes.
    [UnityTearDown]
    public IEnumerator TearDown()
    {
        Time.timeScale = 1f;
        Scene empty = SceneManager.CreateScene("DialogueFlowTests_Empty_" + Time.frameCount);
        SceneManager.SetActiveScene(empty);
        for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s != empty && s.isLoaded)
            {
                yield return SceneManager.UnloadSceneAsync(s);
            }
        }
        SetUp();
        yield return null;
    }

    // One frame, counting each dialogue start exactly once.
    private IEnumerator Frame()
    {
        yield return null;
        string s = Sequence;
        if (s != null && s != lastSequence)
        {
            starts[s] = starts.TryGetValue(s, out int n) ? n + 1 : 1;
        }
        lastSequence = s;
    }

    private IEnumerator Until(Func<bool> condition, float realSeconds)
    {
        float end = Time.realtimeSinceStartup + realSeconds;
        while (!condition() && Time.realtimeSinceStartup < end)
        {
            yield return Frame();
        }
    }

    private IEnumerator ForRealSeconds(float seconds, Action eachFrame)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end)
        {
            eachFrame();
            yield return Frame();
        }
    }

    // Number of lines in the sequence the last ReadAll read, taken from Ronit's dialogue asset (so wording edits that
    // split or merge lines do not need test changes).
    private int lastSequenceLineCount;

    // Clicks through the active sequence line by line, checking 'mustHold' before each click; returns the lines shown.
    private IEnumerator ReadAll(List<string> lines, Func<string> mustHold = null)
    {
        string sequence = Sequence;
        lastSequenceLineCount = sequence != null ? ((System.Collections.ICollection)Get(Get(Manager, "_activeSequence"), "lines")).Count : 0;
        for (int guard = 0; Sequence == sequence && guard < 400; guard++)
        {
            if ((bool)Get(Manager, "_isTyping"))
            {
                Click(); // finish the typewriter
            }
            yield return Frame();
            lines.Add($"{Speaker}: {Body}");
            string problem = mustHold?.Invoke();
            Assert.IsNull(problem, $"'{sequence}' line {lines.Count}: {problem}");
            Click();
            yield return Frame();
        }
    }

    private static void RemoveEnemies(WaveEncounter encounter)
    {
        foreach (GameObject enemy in ((List<GameObject>)Get(encounter, "activeEnemies")).ToList())
        {
            if (enemy) Object.Destroy(enemy);
        }
    }

    // Removes wave w's enemies as they spawn until the wave is over (dialogue up, next wave, or completion).
    private IEnumerator ClearWave(WaveEncounter encounter, int w)
    {
        yield return Until(() => encounter.CurrentWaveIndex == w && (encounter.State == WaveEncounter.EncounterState.Spawning || encounter.State == WaveEncounter.EncounterState.Clearing), 60f);
        Assert.AreEqual(w, encounter.CurrentWaveIndex, $"Wave {w + 1} should start");
        float end = Time.realtimeSinceStartup + 120f;
        while (!(DialogueActive || encounter.CurrentWaveIndex > w || encounter.IsCompleted) && Time.realtimeSinceStartup < end)
        {
            RemoveEnemies(encounter);
            yield return Frame();
        }
    }

    // Types into Ronit's name field on the TitleScreen the way a player does (focus it, then key presses), after checking it
    // is on screen and usable, then presses Start! through its button.
    private IEnumerator EnterNameAndStart(string typed)
    {
        Object title = Object.FindAnyObjectByType(DialogueType("TitleScreenController"));
        Assert.IsNotNull(title, "TitleScreen has its TitleScreenController");
        var input = Get(title, "playerNameInput") as Component;
        Assert.IsTrue(input && input.gameObject.activeInHierarchy, "The name field is shown on the TitleScreen");
        Assert.IsTrue((bool)Get(input, "interactable"), "The name field accepts input");
        var corners = new Vector3[4];
        ((RectTransform)input.transform).GetWorldCorners(corners); // screen pixels on an overlay canvas
        Assert.IsTrue(corners[0].x >= 0f && corners[0].y >= 0f && corners[2].x <= Screen.width && corners[2].y <= Screen.height &&
                      corners[2].x - corners[0].x > 20f, $"The name field is fully on screen ({corners[0]} - {corners[2]}, screen {Screen.width}x{Screen.height})");
        StringAssert.Contains("Johnson", (string)Get(Get(input, "placeholder"), "text"), "The field says a blank name means Johnson");

        input.GetType().GetMethod("ActivateInputField").Invoke(input, null);
        yield return Frame();
        yield return Frame();
        Assert.IsTrue((bool)Get(input, "isFocused"), "The name field takes keyboard focus");
        MethodInfo process = input.GetType().GetMethod("ProcessEvent", new[] { typeof(Event) });
        foreach (char c in typed)
        {
            process.Invoke(input, new object[] { new Event { type = EventType.KeyDown, character = c } });
        }
        yield return Frame();
        Assert.AreEqual(typed, (string)Get(input, "text"), "What was typed is in the name field");

        ((UnityEngine.Events.UnityEvent)Get(Get(title, "startButton"), "onClick")).Invoke();
    }

    private static void AssertNameUsed(string sequence, List<string> lines, string expectedName)
    {
        string all = string.Join("\n", lines);
        StringAssert.DoesNotContain("{PLAYER_NAME}", all, $"'{sequence}' shows the raw name token");
        StringAssert.DoesNotContain("[name]", all, $"'{sequence}' shows the raw [name] text");
        if (expectedName != "Johnson")
        {
            StringAssert.DoesNotContain("Johnson", all, $"'{sequence}' uses the default name instead of the typed one");
        }
    }

    [UnityTest, Timeout(900000)]
    public IEnumerator FullFlow_CustomName_TitleIntroLevelBossDebriefing_EachDialogueOnce()
    {
        yield return FullFlow("Rook", "Rook");
    }

    [UnityTest, Timeout(900000)]
    public IEnumerator FullFlow_BlankName_UsesJohnson()
    {
        yield return FullFlow("", "Johnson");
    }

    private IEnumerator FullFlow(string typed, string expectedName)
    {
        SceneManager.LoadScene("TitleScreen");
        yield return Until(() => ActiveScene == "TitleScreen", 20f);
        Assert.AreEqual("TitleScreen", ActiveScene);
        yield return ForRealSeconds(0.5f, () => { });
        yield return EnterNameAndStart(typed);

        // Intro
        yield return Until(() => ActiveScene == "Intro" && DialogueActive, 20f);
        Assert.AreEqual("Intro", ActiveScene, "Start leads to Intro");
        Assert.AreEqual("Intro", Sequence, "Intro plays Ronit's opening dialogue");
        Assert.IsTrue(PanelShown, "Intro dialogue panel visible");
        var introLines = new List<string>();
        yield return ReadAll(introLines, () => ActiveScene == "Intro" ? null : "left Intro before its last line");
        AssertNameUsed("Intro", introLines, expectedName);
        Assert.IsTrue(introLines.Any(l => l.Contains($"Major {expectedName}, over.")), $"Intro uses the name '{expectedName}'");

        // Level
        yield return Until(() => ActiveScene == Level, 20f);
        Assert.AreEqual(Level, ActiveScene, "Intro's last line leads to the level");
        yield return null;
        WaveEncounter encounter = Object.FindAnyObjectByType<WaveEncounter>();
        TestPlayerShip ship = Object.FindAnyObjectByType<TestPlayerShip>();
        Object.FindAnyObjectByType<TestPlayerHealth>().Configure(100000, 1f);
        EncounterDebugHUD hud = Object.FindAnyObjectByType<EncounterDebugHUD>();
        yield return null;
        Assert.IsTrue(hud.ControlsVisible, "Controls bar shown when the level starts");
        Assert.AreEqual(Level, Manager.gameObject.scene.name, "The level has its own DialogueManager");
        Assert.AreEqual(AfterWave.Length, encounter.WaveCount, "Waves 1-3 plus the boss");
        Assert.IsFalse(DialogueActive, "No dialogue at level start");

        for (int w = 0; w < encounter.WaveCount; w++)
        {
            yield return ClearWave(encounter, w);
            if (AfterWave[w] == null)
            {
                yield return Until(() => encounter.CurrentWaveIndex > w, 30f);
                Assert.Greater(encounter.CurrentWaveIndex, w, $"Wave {w + 1} leads straight into the next wave");
                Assert.IsFalse(starts.Keys.Any(k => k != "Intro" && !AfterWave.Take(w).Contains(k)), $"No dialogue after wave {w + 1}");
                continue;
            }
            Assert.AreEqual(AfterWave[w], Sequence, $"After wave {w + 1}");
            Assert.IsTrue(PanelShown, $"Dialogue panel visible after wave {w + 1}");
            Assert.IsTrue(Time.timeScale == 0f && encounter.HoldAfterWave && !ship.enabled, $"Gameplay paused during the dialogue after wave {w + 1}");
            Assert.IsFalse(hud.ControlsVisible, $"Controls bar hidden during the dialogue after wave {w + 1}");

            // Leave the first line up for 3 real seconds: nothing may move on meanwhile.
            int index = encounter.CurrentWaveIndex;
            bool held = true;
            yield return ForRealSeconds(3f, () => held &= DialogueActive && encounter.CurrentWaveIndex == index &&
                encounter.State != WaveEncounter.EncounterState.Spawning && !encounter.IsCompleted && ActiveScene == Level);
            Assert.IsTrue(held, $"The encounter waits while the dialogue after wave {w + 1} is showing");

            var lines = new List<string>();
            yield return ReadAll(lines, () =>
                encounter.CurrentWaveIndex != index || encounter.IsCompleted ? "the encounter moved on before the last line" :
                ActiveScene != Level ? "the scene changed before the last line" : null);
            Debug.Log($"[DialogueFlow] After wave {w + 1} ({AfterWave[w]}):\n  " + string.Join("\n  ", lines));
            AssertNameUsed(AfterWave[w], lines, expectedName);
            if (w == 0)
            {
                Assert.IsTrue(lines.Any(l => l.Contains($"Major {expectedName} of the Solar Divers")), "The wave 1 line that showed [name] now uses the player's name");
            }
            if (w < encounter.WaveCount - 1)
            {
                Assert.IsTrue(Time.timeScale == 1f && ship.enabled && !encounter.HoldAfterWave, $"Gameplay resumes after the dialogue after wave {w + 1}");
                Assert.IsTrue(hud.ControlsVisible, $"Controls bar back after the dialogue after wave {w + 1}");
            }
            else
            {
                Assert.AreEqual(lastSequenceLineCount, lines.Count, "All of Ronit's 'After Wave 3' lines are shown after the boss");
                StringAssert.Contains("leaving Martian orbital space", string.Join(" ", lines));
                Assert.IsTrue(lines.Any(l => l.Contains($"Major {expectedName} to Admiral Vandham")), "The final dialogue uses the player's name");
                Assert.AreEqual(Level, ActiveScene, "Still in the level right after the last line");
            }
        }

        // Debriefing
        yield return Until(() => ActiveScene == "DebriefingScene" && DialogueActive, 20f);
        Assert.AreEqual("DebriefingScene", ActiveScene, "The last line after the boss leads to Debriefing");
        Assert.AreEqual("Debriefing", Sequence, "Debriefing plays Ronit's L3 dialogue");
        Assert.AreEqual(1f, Time.timeScale, "Time runs normally in Debriefing");
        var debriefLines = new List<string>();
        // Mercury Intro may not load (or even start loading) while any Debriefing line is still showing.
        yield return ReadAll(debriefLines, () =>
            ActiveScene != "DebriefingScene" || sceneLoads.Contains("MercuryIntro") ? "left Debriefing before its last line" : null);
        AssertNameUsed("Debriefing", debriefLines, expectedName);
        Assert.IsTrue(debriefLines.Any(l => l.Contains($"Major {expectedName}, reporting for duty.")), "Debriefing uses the player's name");
        Assert.AreEqual(1, sceneLoads.Count(s => s == "DebriefingScene"), "Debriefing loaded once");

        // Mercury Intro, after the player advances past the last Debriefing line.
        yield return Until(() => ActiveScene == "MercuryIntro" && DialogueActive, 20f);
        Assert.AreEqual("MercuryIntro", ActiveScene, "Advancing past the last Debriefing line leads to Mercury Intro");
        Assert.AreEqual("MercuryIntro", Sequence, "Mercury Intro plays Ronit's Mercury dialogue");
        Assert.IsTrue(PanelShown, "Mercury Intro dialogue panel visible");
        Assert.AreEqual(Time.timeScale, 1f, "Time runs normally in Mercury Intro");
        var mercuryLines = new List<string>();
        yield return ReadAll(mercuryLines, () => ActiveScene == "MercuryIntro" ? null : "left Mercury Intro before its last line");
        Debug.Log("[DialogueFlow] Mercury Intro:\n  " + string.Join("\n  ", mercuryLines));
        AssertNameUsed("MercuryIntro", mercuryLines, expectedName);
        yield return ForRealSeconds(3f, () => { });
        Assert.AreEqual("MercuryIntro", ActiveScene, "Mercury Intro is the last scene of the flow");
        Assert.AreEqual(1, sceneLoads.Count(s => s == "MercuryIntro"), "Mercury Intro loads exactly once");
        CollectionAssert.AreEqual(new[] { "TitleScreen", "Intro", Level, "DebriefingScene", "MercuryIntro" }, sceneLoads,
            "Scene order: TitleScreen -> Intro -> Level -> Debriefing -> Mercury Intro, each once");

        foreach (KeyValuePair<string, int> kv in starts)
        {
            Assert.AreEqual(1, kv.Value, $"'{kv.Key}' should play exactly once in the full flow");
        }
        CollectionAssert.IsSubsetOf(new[] { "Intro", "TutorialWave1", "TutorialWave2", "TutorialWave3 1", "Debriefing", "MercuryIntro" }, starts.Keys);
    }

    [UnityTest, Timeout(600000)]
    public IEnumerator Restart_DuringDialogue_ClearsIt_AndStartsTheLevelFresh()
    {
        SceneManager.LoadScene(Level);
        yield return Until(() => ActiveScene == Level, 20f);
        yield return null;
        WaveEncounter encounter = Object.FindAnyObjectByType<WaveEncounter>();
        EncounterTestHarness harness = Object.FindAnyObjectByType<EncounterTestHarness>();
        TestPlayerShip ship = Object.FindAnyObjectByType<TestPlayerShip>();
        Object.FindAnyObjectByType<TestPlayerHealth>().Configure(100000, 1f);
        EncounterDebugHUD hud = Object.FindAnyObjectByType<EncounterDebugHUD>();

        // Restart in the middle of the wave 1 dialogue.
        yield return ClearWave(encounter, 0);
        Assert.AreEqual("TutorialWave1", Sequence);
        Assert.IsFalse(hud.ControlsVisible, "Controls bar hidden during the dialogue");
        Click();
        Click();
        yield return Frame();
        harness.PressRestartKey(); // what R does during a dialogue: full restart
        yield return Frame();
        yield return Frame();
        Assert.IsFalse(DialogueActive || PanelShown, "Restart clears and hides the dialogue");
        Assert.IsTrue(Time.timeScale == 1f && ship.enabled, "Restart unpauses");
        Assert.IsTrue(hud.ControlsVisible, "Restart brings the controls bar back");
        Assert.IsTrue(encounter.CurrentWaveIndex == 0 && encounter.State == WaveEncounter.EncounterState.WaitingForWave &&
                      encounter.AliveCount == 0 && !encounter.HoldAfterWave, "The level starts fresh at wave 1");

        // The fresh run plays the wave 1 dialogue again, from its first line.
        yield return ClearWave(encounter, 0);
        Assert.AreEqual("TutorialWave1", Sequence, "Wave 1 dialogue plays again on the fresh run");
        StringAssert.StartsWith("Sinclair", Speaker);
        Assert.AreEqual(2, starts["TutorialWave1"], "Once per run");
        yield return ReadAll(new List<string>());

        // R during wave 2 gameplay (not defeated) is still a full restart back to wave 1.
        yield return Until(() => encounter.CurrentWaveIndex == 1 && encounter.State == WaveEncounter.EncounterState.Spawning && encounter.AliveCount > 0, 60f);
        Assert.IsTrue(encounter.CurrentWaveIndex == 1 && encounter.AliveCount > 0, "Wave 2 under way");
        harness.PressRestartKey();
        yield return Frame();
        Assert.IsTrue(encounter.CurrentWaveIndex == 0 && encounter.State == WaveEncounter.EncounterState.WaitingForWave &&
                      encounter.AliveCount == 0 && encounter.SpawnedCount == 0, "R during gameplay restarts the whole level at wave 1");
        yield return ClearWave(encounter, 0);
        Assert.AreEqual("TutorialWave1", Sequence, "Wave 1 dialogue plays on the restarted run");
        yield return ReadAll(new List<string>());

        yield return ClearWave(encounter, 1);
        yield return ReadAll(new List<string>());
        yield return ClearWave(encounter, 2);
        yield return ClearWave(encounter, 3);

        // Restart during the final dialogue: no Debriefing.
        Assert.AreEqual("TutorialWave3 1", Sequence, "Final dialogue after the boss");
        harness.PressRestartKey(); // R: full restart
        yield return Frame();
        yield return Frame();
        Assert.IsTrue(!DialogueActive && Time.timeScale == 1f && encounter.CurrentWaveIndex == 0 && !encounter.IsCompleted,
            "Restart during the final dialogue clears it, unpauses and goes back to wave 1");
        Assert.IsTrue(hud.ControlsVisible, "Restart during the final dialogue brings the controls bar back");
        yield return ForRealSeconds(4f, () => { });
        Assert.AreEqual(Level, ActiveScene, "Debriefing does not load after restarting during the final dialogue");
    }

    private static int CountShots() =>
        Object.FindObjectsByType<TestEnemyBullet>(FindObjectsSortMode.None).Length +
        Object.FindObjectsByType<TestHomingRocket>(FindObjectsSortMode.None).Length +
        Object.FindObjectsByType<TestProjectile>(FindObjectsSortMode.None).Length;

    private static Behaviour AbelController() =>
        Object.FindObjectsByType<Behaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault(b => b.GetType().Name == "PlayerController");

    // Holds a direction through Abel's PlayerController movement (what the Move action does each frame).
    private IEnumerator HoldMove(Vector2 direction, float seconds)
    {
        Behaviour abel = AbelController();
        MethodInfo move = abel.GetType().GetMethod("HandleMovement", Any);
        float end = Time.realtimeSinceStartup + seconds;
        while (Time.realtimeSinceStartup < end)
        {
            move.Invoke(abel, new object[] { direction });
            yield return Frame();
        }
    }

    // The ship is on screen and can reach the top and bottom of the normal play area (boundary walls ride with the rig).
    private IEnumerator AssertShipOnScreenAndMoves(TestPlayerShip ship, string when)
    {
        Camera cam = Camera.main;
        Vector3 view = cam.WorldToViewportPoint(ship.transform.position);
        Assert.IsTrue(view.z > 0f && view.x > 0.05f && view.x < 0.95f && view.y > 0.05f && view.y < 0.95f,
            $"{when}: the ship is on screen (view {view:F2})");
        yield return HoldMove(Vector2.up, 2f);
        float top = cam.WorldToViewportPoint(ship.transform.position).y;
        yield return HoldMove(Vector2.down, 2f);
        float bottom = cam.WorldToViewportPoint(ship.transform.position).y;
        Debug.Log($"[DialogueFlow] {when}: ship reach view y {bottom:F2} .. {top:F2}");
        Assert.IsTrue(top > 0.6f && top < 0.95f, $"{when}: holding Up reaches the normal top of the play area (view y {top:F2})");
        Assert.IsTrue(bottom > 0.05f && bottom < 0.3f, $"{when}: holding Down reaches the normal bottom, still on screen (view y {bottom:F2})");
        yield return HoldMove(Vector2.up, 0.5f);
    }

    // Lets wave w run with its enemies alive (and firing) until it is well under way, then destroys the ship and retries
    // with R, checking the retry starts that same wave cleanly.
    private IEnumerator DieAndRetry(WaveEncounter encounter, EncounterTestHarness harness, TestPlayerHealth health, TestPlayerShip ship,
        EncounterDebugHUD hud, int w, List<int> started)
    {
        yield return Until(() => encounter.CurrentWaveIndex == w && encounter.State == WaveEncounter.EncounterState.Spawning && encounter.AliveCount > 0, 60f);
        yield return ForRealSeconds(4f, () => { }); // enemies on screen and attacking
        int spawnedBefore = 0;
        for (int i = 0; i < w; i++) spawnedBefore += encounter.Waves[i].TotalEnemies;
        Assert.Greater(encounter.SpawnedCount, spawnedBefore, $"Wave {w + 1} has spawned enemies before the defeat");
        Assert.Greater(encounter.AliveCount, 0, $"Wave {w + 1} enemies are on screen before the defeat");

        // Partial damage first, then the killing hit.
        Assert.IsTrue(health.TryTakeHit(2), "The ship takes damage");
        Assert.Less(health.HitsRemaining, health.MaxHits);
        health.TryTakeHit(health.MaxHits);
        yield return Frame();
        Assert.IsTrue(health.IsDefeated && encounter.IsFailed && !ship.enabled, $"Defeat in wave {w + 1} fails the encounter and stops the ship");
        yield return ForRealSeconds(1f, () => { });
        Assert.IsTrue(hud.ResultVisible && hud.ResultTitle == "SHIP DESTROYED", "Defeat screen shown");
        StringAssert.Contains($"retry wave {w + 1}", hud.ResultBody, "The defeat screen says which wave R retries");
        int leftoverEnemies = encounter.AliveCount;
        int leftoverShots = CountShots();
        Debug.Log($"[DialogueFlow] Defeat in wave {w + 1}: {leftoverEnemies} enemies and {leftoverShots} shots left over before retry.");
        started.Clear();

        harness.PressRestartKey(); // R after defeat
        yield return Frame();
        yield return Frame();
        Assert.AreEqual(w, encounter.CurrentWaveIndex, $"R after defeat retries wave {w + 1}");
        Assert.AreEqual(WaveEncounter.EncounterState.WaitingForWave, encounter.State, "The retried wave starts from its beginning");
        Assert.AreEqual(0, encounter.AliveCount, "No enemies left from the failed attempt");
        Assert.AreEqual(0, Object.FindObjectsByType<TestEnemyMover>(FindObjectsSortMode.None).Length, "No enemy objects left over");
        Assert.AreEqual(0, CountShots(), "No shots left from the failed attempt");
        Assert.AreEqual(spawnedBefore, encounter.SpawnedCount, "Tallies back to where the wave began");
        Assert.IsTrue(!health.IsDefeated && health.HitsRemaining == health.MaxHits, "Full hull after retry");
        Assert.IsTrue(ship.enabled && AbelController().enabled, "Ship and controls back on");
        Assert.IsTrue(!hud.ResultVisible && hud.ControlsVisible, "Defeat screen gone, controls bar shown");
        Assert.IsTrue(!DialogueActive && Time.timeScale == 1f, "No dialogue, game running");
        Assert.Greater(Object.FindAnyObjectByType<RailPathFollower>().Travelled, 20f, "The rail had moved on before the retry (it is not sent back)");
        yield return AssertShipOnScreenAndMoves(ship, $"Right after retrying wave {w + 1}");

        yield return Until(() => encounter.State == WaveEncounter.EncounterState.Spawning, 30f);
        CollectionAssert.AreEqual(new[] { w }, started, $"Only wave {w + 1} starts again (earlier waves are not replayed)");
    }

    [UnityTest, Timeout(900000)]
    public IEnumerator Defeat_RetriesTheSameWave_Wave2AndBoss_ThenReachesDebriefing()
    {
        SceneManager.LoadScene(Level);
        yield return Until(() => ActiveScene == Level, 20f);
        yield return null;
        WaveEncounter encounter = Object.FindAnyObjectByType<WaveEncounter>();
        EncounterTestHarness harness = Object.FindAnyObjectByType<EncounterTestHarness>();
        TestPlayerShip ship = Object.FindAnyObjectByType<TestPlayerShip>();
        TestPlayerHealth health = Object.FindAnyObjectByType<TestPlayerHealth>();
        health.Configure(100000, 0f); // no accidental defeats; the test destroys the ship itself
        EncounterDebugHUD hud = Object.FindAnyObjectByType<EncounterDebugHUD>();
        var started = new List<int>();
        encounter.onWaveStarted.AddListener(started.Add);

        yield return ClearWave(encounter, 0);
        Assert.AreEqual("TutorialWave1", Sequence);
        yield return ReadAll(new List<string>());

        // Defeat in wave 2: retry wave 2 only; wave 1 and its dialogue are not replayed.
        yield return DieAndRetry(encounter, harness, health, ship, hud, 1, started);
        Assert.AreEqual(1, starts["TutorialWave1"], "Wave 1 dialogue not replayed by the retry");
        yield return ClearWave(encounter, 1);
        Assert.AreEqual("TutorialWave2", Sequence, "Wave 2 dialogue plays after the retried wave 2");
        yield return ReadAll(new List<string>());
        yield return AssertShipOnScreenAndMoves(ship, "After the wave 2 dialogue (following a retry)");
        yield return ClearWave(encounter, 2);

        // Defeat in the boss fight: retry the boss.
        yield return DieAndRetry(encounter, harness, health, ship, hud, 3, started);
        yield return ClearWave(encounter, 3);
        Assert.AreEqual("TutorialWave3 1", Sequence, "Final dialogue after the retried boss");
        var lines = new List<string>();
        yield return ReadAll(lines, () => ActiveScene != Level ? "the scene changed before the last line" : null);
        Assert.AreEqual(lastSequenceLineCount, lines.Count, "All 'After Wave 3' lines shown");

        yield return Until(() => ActiveScene == "DebriefingScene" && DialogueActive, 20f);
        Assert.AreEqual("DebriefingScene", ActiveScene, "The level still reaches Debriefing after retries");
        Assert.AreEqual("Debriefing", Sequence);
        foreach (KeyValuePair<string, int> kv in starts)
        {
            Assert.AreEqual(1, kv.Value, $"'{kv.Key}' plays exactly once despite the retries");
        }
        CollectionAssert.IsSubsetOf(new[] { "TutorialWave1", "TutorialWave2", "TutorialWave3 1", "Debriefing" }, starts.Keys);
    }
}
#endif
