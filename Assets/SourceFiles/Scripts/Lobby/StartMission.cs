using UnityEngine;
using UnityEngine.SceneManagement;

public class StartMission : MonoBehaviour
{
    public void Play()
    {
        var m = GameSession.SelectedMission;
        if (m == null) return;
        SceneManager.LoadScene(m.sceneName);
    }
}