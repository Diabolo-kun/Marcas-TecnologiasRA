using UnityEngine;
using Vuforia;

// IMPORTANTE: el nombre de la clase debe coincidir con el nombre del archivo (VuforiaCardRandom.cs)
public class VuforiaCardRandom : MonoBehaviour
{
    [Header("Referencias")]
    public CardView cardViewComponent; // Arrastra aquí tu objeto carta

    [Header("Las 3 Combinaciones de Cartas")]
    public CardData[] cardCombinations = new CardData[3];

    [Header("Opciones")]
    [Tooltip("Si está activo, la carta solo se muestra cuando el target se ve realmente (TRACKED). " +
             "Si se desactiva, también se mostrará en EXTENDED_TRACKED y no desaparecerá al perder el target.")]
    public bool onlyWhenTracked = true;

    private ObserverBehaviour observer;
    private bool isVisible = false;

    private void Awake()
    {
        observer = GetComponent<ObserverBehaviour>();
    }

    private void OnEnable()
    {
        if (observer != null)
            observer.OnTargetStatusChanged += HandleTargetStatusChanged;
    }

    private void OnDisable()
    {
        if (observer != null)
            observer.OnTargetStatusChanged -= HandleTargetStatusChanged;
    }

    private void Start()
    {
        // La carta empieza oculta hasta que se detecte el target
        if (cardViewComponent != null)
            cardViewComponent.gameObject.SetActive(false);
    }

    // Escuchamos directamente a Vuforia para no depender del StatusFilter del DefaultObserverEventHandler
    private void HandleTargetStatusChanged(ObserverBehaviour behaviour, TargetStatus targetStatus)
    {
        bool tracked = targetStatus.Status == Status.TRACKED ||
                       (!onlyWhenTracked && (targetStatus.Status == Status.EXTENDED_TRACKED ||
                                             targetStatus.Status == Status.LIMITED));

        if (tracked && !isVisible)
            OnTrackingFound();
        else if (!tracked && isVisible)
            OnTrackingLost();
    }

    public void OnTrackingFound()
    {
        isVisible = true;
        SelectRandomCard();

        if (cardViewComponent != null)
            cardViewComponent.gameObject.SetActive(true);
    }

    public void OnTrackingLost()
    {
        isVisible = false;

        if (cardViewComponent != null)
            cardViewComponent.gameObject.SetActive(false);
    }

    public void SelectRandomCard()
    {
        if (cardCombinations == null || cardCombinations.Length == 0) return;
        if (cardViewComponent == null) return;

        // Elegir una combinación al azar de las 3
        int randomIndex = Random.Range(0, cardCombinations.Length);
        CardData selectedData = cardCombinations[randomIndex];

        // Aplicar los sprites correspondientes (cara y dorso)
        cardViewComponent.Initialize(selectedData);

        Debug.Log($"[Vuforia] Nueva carta aleatoria seleccionada: {selectedData.cardName}");
    }
}
