using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(TargetPlaneSpawner))]
public class TargetPlaneSpawnerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        TargetPlaneSpawner spawner = (TargetPlaneSpawner)target;

        // Dibuja todas las variables y campos normales del script
        DrawDefaultInspector();

        EditorGUILayout.Space(15);
        EditorGUILayout.LabelField("ACCIONES RÁPIDAS (MODO EDICIÓN)", EditorStyles.boldLabel);

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);

        GUI.backgroundColor = new Color(0.2f, 0.85f, 0.4f, 1f);
        if (GUILayout.Button("▶ Generar Globos (Prueba Inmediata)", GUILayout.Height(36)))
        {
            Undo.RecordObject(spawner, "Generar Objetos");
            spawner.GenerateObjects();
            SceneView.RepaintAll();
        }

        GUI.backgroundColor = new Color(0.95f, 0.35f, 0.35f, 1f);
        if (GUILayout.Button("🗑️ Limpiar Globos", GUILayout.Height(28)))
        {
            Undo.RecordObject(spawner, "Limpiar Objetos");
            spawner.ClearSpawnedObjects();
            SceneView.RepaintAll();
        }

        GUI.backgroundColor = new Color(0.3f, 0.7f, 1f, 1f);
        if (GUILayout.Button("📐 Calibrar Esquinas en la Escena", GUILayout.Height(28)))
        {
            Undo.RecordObject(spawner, "Calibrar Esquinas");
            spawner.AutoSetupCornerObjects();
            SceneView.RepaintAll();
        }

        GUI.backgroundColor = Color.white;
        EditorGUILayout.EndVertical();

        EditorGUILayout.HelpBox(
            "Pulsa 'Generar Globos' para probar puntos aleatorios y distancias sin necesidad de dar Play.",
            MessageType.Info
        );
    }
}
