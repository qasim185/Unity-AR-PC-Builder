using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class PartCardUI : MonoBehaviour
{
    [Header("UI Elements")]
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI specsText;
    [SerializeField] private Image iconImage;
    [SerializeField] private Button selectButton;
    [SerializeField] private Button infoButton;

    public TextMeshProUGUI NameText => nameText;
    public TextMeshProUGUI SpecsText => specsText;
    public Image IconImage => iconImage;
    public Button SelectButton => selectButton;
    public Button InfoButton => infoButton;

    public void Setup(string partName, string specs, Sprite icon, Action onSelected, Action onInfo = null)
    {
        if (nameText != null)
        {
            nameText.text = partName;
            nameText.overflowMode = TextOverflowModes.Truncate;
        }

        if (specsText != null)
        {
            specsText.text = specs;
            specsText.overflowMode = TextOverflowModes.Truncate;
        }

        if (iconImage != null)
        {
            if (icon != null)
            {
                iconImage.sprite = icon;
                iconImage.color = Color.white;
                iconImage.preserveAspect = true;
                iconImage.gameObject.SetActive(true);
            }
            else
            {
                iconImage.preserveAspect = true;
            }
        }

        if (selectButton != null)
        {
            selectButton.onClick.RemoveAllListeners();
            if (onSelected != null)
            {
                selectButton.onClick.AddListener(() => onSelected.Invoke());
            }
        }

        if (infoButton != null)
        {
            infoButton.onClick.RemoveAllListeners();
            if (onInfo != null)
            {
                infoButton.onClick.AddListener(() => onInfo.Invoke());
            }
        }
    }

    public void SetReferences(TextMeshProUGUI nameTxt, TextMeshProUGUI specsTxt, Image iconImg, Button btn, Button infoBtn = null)
    {
        nameText = nameTxt;
        specsText = specsTxt;
        iconImage = iconImg;
        selectButton = btn;
        if (infoBtn != null) infoButton = infoBtn;
    }
}
