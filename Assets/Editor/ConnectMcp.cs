using UnityEditor;
using MCPForUnity.Editor.Services;
using UnityEngine;

[InitializeOnLoad]
public static class ConnectMcp
{
    private static double nextCheckTime = 0;

    static ConnectMcp()
    {
        Application.runInBackground = true;
        EditorApplication.delayCall += async () =>
        {
            await TryConnectAsync();
        };

        EditorApplication.update += () =>
        {
            if (EditorApplication.timeSinceStartup > nextCheckTime)
            {
                nextCheckTime = EditorApplication.timeSinceStartup + 5.0;
                if (!MCPServiceLocator.Bridge.IsRunning)
                {
                    _ = TryConnectAsync();
                }
            }
        };
    }

    private static async System.Threading.Tasks.Task TryConnectAsync()
    {
        try
        {
            bool started = await MCPServiceLocator.Bridge.StartAsync();
            if (started)
            {
                Debug.Log("[ConnectMcp] Bridge connected successfully.");
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError("[ConnectMcp] Error connecting bridge: " + ex.Message);
        }
    }
}


