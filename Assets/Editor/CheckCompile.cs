using UnityEditor;
using UnityEditor.Compilation;
using UnityEngine;

public class CheckCompile
{
    private static int errorCount = 0;

    [MenuItem("Tools/Check Compile Errors")]
    public static void Check()
    {
        errorCount = 0;
        CompilationPipeline.assemblyCompilationFinished += OnAssemblyCompiled;
        CompilationPipeline.compilationFinished += OnCompilationFinished;
        CompilationPipeline.RequestScriptCompilation();
    }

    private static void OnAssemblyCompiled(string assemblyPath, CompilerMessage[] messages)
    {
        foreach (var m in messages)
        {
            if (m.type == CompilerMessageType.Error) errorCount++;
            string prefix = m.type == CompilerMessageType.Error ? "ERROR" : "WARNING";
            string loc = !string.IsNullOrEmpty(m.file) ? $" {m.file}({m.line},{m.column})" : "";
            Debug.Log($"[{prefix}]{loc}: {m.message}");
        }
    }

    private static void OnCompilationFinished(object obj)
    {
        CompilationPipeline.assemblyCompilationFinished -= OnAssemblyCompiled;
        CompilationPipeline.compilationFinished -= OnCompilationFinished;
        Debug.Log($"=== Compile check finished. Errors: {errorCount} ===");
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(errorCount > 0 ? 1 : 0);
        }
    }
}
