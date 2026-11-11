#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector personalizado en español para GroundPlaneController (Práctica 3 - Ground Plane).
/// Facilita la modificación rápida en clase de los objetos virtuales, sus sprites/colores,
/// el indicador de plano y la prueba directa de todas las acciones.
/// </summary>
[CustomEditor(typeof(GroundPlaneController))]
public class GroundPlaneControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        GroundPlaneController ctrl = (GroundPlaneController)target;

        EditorGUILayout.Space(4);
        EditorGUILayout.HelpBox(
            "PRÁCTICA 3 - VUFORIA GROUND PLANE (SIN MARCAS)\n" +
            "• Para modificar la apariencia/carta/color de cada uno de los 3 elementos, edita las plantillas dentro de 'Ground Plane Stage' o usa los accesos rápidos de abajo.\n" +
            "• Para cambiar el indicador visual del suelo (Plane Indicator), selecciónalo en 'Plane Finder'.",
            MessageType.Info);

        DrawDefaultInspector();

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Personalización Rápida de los 3 Elementos", EditorStyles.boldLabel);

        DrawQuickTemplateEditor("Elemento 1 (Carta Joker 3D)", ctrl.cardPedestalTemplate, true);
        DrawQuickTemplateEditor("Elemento 2 (Globo 3D)", ctrl.balloonTemplate, false);
        DrawQuickTemplateEditor("Elemento 3 (Trofeo Fichas 3D)", ctrl.trophyTemplate, false);

        if (Application.isPlaying)
        {
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("Panel de Prueba Rápida (En Play Mode)", EditorStyles.boldLabel);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Elegir [1] Carta")) ctrl.SelectObjectToPlace(0);
            if (GUILayout.Button("Elegir [2] Globo")) ctrl.SelectObjectToPlace(1);
            if (GUILayout.Button("Elegir [3] Trofeo")) ctrl.SelectObjectToPlace(2);
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Girar / Voltear")) ctrl.ActionRotateSelected();
            if (GUILayout.Button("Escalar +")) ctrl.ActionScaleUpSelected();
            if (GUILayout.Button("Escalar -")) ctrl.ActionScaleDownSelected();
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Cambiar Color / Joker")) ctrl.ActionChangeColorOrJokerSelected();
            if (GUILayout.Button("Animar / Saltar")) ctrl.ActionAnimateSelected();
            if (GUILayout.Button("Eliminar Seleccionado")) ctrl.ActionDeleteSelected();
            EditorGUILayout.EndHorizontal();
        }
    }

    private void DrawQuickTemplateEditor(string title, GroundPlaneObjectInteractable item, bool isCard)
    {
        if (item == null)
            return;

        EditorGUILayout.BeginVertical("box");
        EditorGUILayout.LabelField(title, EditorStyles.miniBoldLabel);

        EditorGUI.BeginChangeCheck();
        string newName = EditorGUILayout.TextField("Nombre en UI", item.displayName);
        Sprite newFront = item.customInitialFrontSprite;
        if (isCard || item.cardView != null)
        {
            newFront = (Sprite)EditorGUILayout.ObjectField("Sprite de Carta (Joker)", item.customInitialFrontSprite, typeof(Sprite), false);
        }
        bool useColor = EditorGUILayout.Toggle("Usar Color Inicial Propio", item.useCustomInitialColor);
        Color newColor = item.customInitialColor;
        if (useColor)
        {
            newColor = EditorGUILayout.ColorField("Color Inicial", item.customInitialColor);
        }

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(item, "Modificar Plantilla Ground Plane");
            item.displayName = newName;
            item.customInitialFrontSprite = newFront;
            item.useCustomInitialColor = useColor;
            item.customInitialColor = newColor;
            item.ApplyInitialCustomization();
            EditorUtility.SetDirty(item);
        }
        EditorGUILayout.EndVertical();
    }
}
#endif

