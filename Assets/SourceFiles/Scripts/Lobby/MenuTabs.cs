using UnityEngine;
using UnityEngine.UI;

public class MenuTabs : MonoBehaviour
{
    [System.Serializable]
    public class Tab
    {
        public Button button;
        public GameObject page;
    }

    public Tab[] tabs;
    public Color activeColor = new Color32(0x2A, 0x47, 0x5E, 0xFF);
    public Color inactiveColor = new Color32(0x17, 0x1A, 0x21, 0xFF);

    void Start()
    {
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            tabs[i].button.onClick.AddListener(() => Open(index));
        }
        Open(0);
    }

    public void Open(int index)
    {
        for (int i = 0; i < tabs.Length; i++)
        {
            bool active = i == index;
            tabs[i].page.SetActive(active);
            tabs[i].button.image.color = active ? activeColor : inactiveColor;
        }
    }
}