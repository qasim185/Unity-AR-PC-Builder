using UnityEngine;
using UnityEngine.SceneManagement;

namespace Knowledge
{
    /// <summary>
    /// Handles scene navigation between ExportsScene1 (Interactive Build) and KnowledgeViewScene.
    /// </summary>
    public class KnowledgeSceneNavigation : MonoBehaviour
    {
        public static void LoadKnowledgeView()
        {
            SceneManager.LoadScene("KnowledgeViewScene");
        }

        public static void LoadInteractiveBuild()
        {
            SceneManager.LoadScene("ExportsScene1");
        }

        public void OpenKnowledgeView() => LoadKnowledgeView();
        public void BackToInteractiveBuild() => LoadInteractiveBuild();
    }
}
