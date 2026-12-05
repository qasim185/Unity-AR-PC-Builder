using UnityEditor;

public class FullCompileCheck
{
    [MenuItem("Tools/Full Compile Check")]
    public static void Run()
    {
        CheckCompile.Check();
    }
}
