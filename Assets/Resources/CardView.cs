using UnityEngine;
using TMPro;

public class CardView : MonoBehaviour
{
    public SpriteRenderer frontRenderer;
    public SpriteRenderer backRenderer;

    [Header("Depuración / Identificación de la Carta")]
    [Tooltip("Texto dentro de la carta donde se muestra su nombre para depuración")]
    public TMP_Text debugNameText;

    [Tooltip("Cámara que mira la carta. Si se deja vacía se usa Camera.main (ARCamera).")]
    public Camera viewCamera;

    private void Awake()
    {
        // El dorso debe estar girado 180º en Y respecto a la cara para que se lea bien por detrás
        if (backRenderer != null)
            backRenderer.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

        // Buscar el texto dentro de los hijos de la carta
        if (debugNameText == null)
            debugNameText = GetComponentInChildren<TMP_Text>(true);
    }

    public void Initialize(CardData data)
    {
        if (data == null) return;

        if (frontRenderer != null)
        {
            frontRenderer.sprite = data.frontSprite;
            frontRenderer.gameObject.SetActive(true); // Asegurar que está activo
        }

        if (backRenderer != null)
        {
            backRenderer.sprite = data.backSprite;
            backRenderer.gameObject.SetActive(true); // Asegurar que está activo
        }

        // Buscar o crear dentro de la carta el texto donde se muestra su nombre para depuración
        SetupDebugNameText(data.cardName);

        UpdateVisibleFace();
    }

    private void SetupDebugNameText(string cardName)
    {
        if (string.IsNullOrEmpty(cardName)) return;

        // 1. Buscar dentro de los hijos de la carta si no está asignado
        if (debugNameText == null)
        {
            debugNameText = GetComponentInChildren<TMP_Text>(true);
        }

        // 2. Si todavía no existe, crearlo dinámicamente como hijo de la carta
        if (debugNameText == null)
        {
            GameObject textObj = new GameObject("DebugCardNameText");
            Transform parentTransform = frontRenderer != null ? frontRenderer.transform : transform;
            textObj.transform.SetParent(parentTransform, false);
            // Colocarlo centrado en la parte superior o sobre la carta
            textObj.transform.localPosition = new Vector3(0f, 0.42f, -0.02f);
            textObj.transform.localRotation = Quaternion.identity;
            textObj.transform.localScale = Vector3.one * 0.12f;

            TextMeshPro tmp = textObj.AddComponent<TextMeshPro>();
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.fontSize = 5;
            tmp.color = new Color(1f, 0.85f, 0.2f, 1f); // Amarillo dorado para lectura clara
            tmp.outlineColor = Color.black;
            tmp.outlineWidth = 0.25f;
            tmp.sortingOrder = 50; // Asegurar renderizado por encima del sprite
            debugNameText = tmp;
        }

        // 3. Asignar el nombre de la carta para depuración
        debugNameText.text = cardName;
        debugNameText.gameObject.SetActive(true);

        Debug.Log($"[CardView Depuración] Nombre de carta '{cardName}' verificado y asignado al texto interior de '{gameObject.name}'.");
    }

    private void LateUpdate()
    {
        UpdateVisibleFace();
    }

    // Los sprites se dibujan por ambos lados y se ordenan por SortingOrder, no por profundidad,
    // así que mostramos solo la cara que mira a la cámara.
    private void UpdateVisibleFace()
    {
        if (viewCamera == null) viewCamera = Camera.main;
        if (viewCamera == null || frontRenderer == null || backRenderer == null) return;

        // Un sprite se ve "de frente" cuando la cámara está en el lado -Z del objeto
        Vector3 toCamera = viewCamera.transform.position - frontRenderer.transform.position;
        bool frontVisible = Vector3.Dot(toCamera, frontRenderer.transform.forward) < 0f;

        frontRenderer.enabled = frontVisible;
        backRenderer.enabled = !frontVisible;

        // El texto de depuración de la carta solo se ve en la cara frontal
        if (debugNameText != null)
        {
            debugNameText.enabled = frontVisible;
        }
    }
}
