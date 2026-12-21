using System.Collections;
using System.Collections.Generic;
using UnityEngine.SceneManagement;

// Scene helpers shared by the Level Waves PlayMode tests. GetSceneByPath returns the first loaded copy, so if a
// failed test ever leaves the test scene loaded, later tests would read that stale copy; these helpers avoid that.
public static class LevelWavesTestScenes
{
    // The most recently loaded copy of the scene at 'path'.
    public static Scene Newest(string path)
    {
        Scene found = default;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.path == path && s.isLoaded)
            {
                found = s;
            }
        }
        return found;
    }

    // The demo level plays Ronit's dialogue after waves and waits for the player to click through it. Wave-only tests
    // bypass it by switching off the scene's WaveDialogueDirector (the game keeps it on; DialogueFlowTests covers it).
    // Found by type name: the director lives in Assembly-CSharp, which this test assembly cannot reference.
    public static void BypassWaveDialogue(Scene scene)
    {
        foreach (UnityEngine.GameObject root in scene.GetRootGameObjects())
        {
            foreach (UnityEngine.Behaviour b in root.GetComponentsInChildren<UnityEngine.Behaviour>(true))
            {
                if (b != null && b.GetType().Name == "WaveDialogueDirector")
                {
                    b.enabled = false;
                    return;
                }
            }
        }
        NUnit.Framework.Assert.Fail($"{scene.name} has no WaveDialogueDirector to bypass");
    }

    // Unloads every loaded copy of the scene at 'path'.
    public static IEnumerator UnloadAll(string path)
    {
        var copies = new List<Scene>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.path == path && s.isLoaded)
            {
                copies.Add(s);
            }
        }
        foreach (Scene s in copies)
        {
            yield return SceneManager.UnloadSceneAsync(s);
        }
    }
}
