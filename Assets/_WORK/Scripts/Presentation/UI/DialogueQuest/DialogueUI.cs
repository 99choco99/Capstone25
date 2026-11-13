using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UniversalGraph;

public class DialogueUI : UIBase
{
    [SerializeField] TextMeshProUGUI speaker;
    [SerializeField] TextMeshProUGUI sentence;


    private DialogueManager dialogueManager;
    private PlayerInputHandler inputHandler;
    private PlayerInteraction playerInteraction;


    private readonly List<DialogueChoiceUI> choicePool = new();
    private int linePromptId;

    public DialogueChoiceUI choicePrefab;
    [SerializeField] private Transform choicePanel;
    [SerializeField] private RectTransform choiceContent;
    [SerializeField] private Button nextButton;


    //============================== 초기화 및 바인드 ==========================
    public override void Initialize()
    {
        dialogueManager = DialogueManager.Instance;
        dialogueManager.ConversationStart += OpenDialogue;
        dialogueManager.ShowLine += DisplayLine;
        dialogueManager.ShowChoices += DisplayChoices;
        dialogueManager.ConversationEnd += CloseDialogue;

        nextButton.onClick.AddListener(NextDialogue);
        nextButton.interactable = false;

        ClearChoices();
    }

    /// <summary>
    /// 플레이어 정보 바인드
    /// </summary>
    public override void BindPlayer(Player player)
    {
        if (inputHandler != null)
            inputHandler.OnUIInteractionPressed -= NextDialogue;

        inputHandler = player.InputHandler;
        playerInteraction = player.Interaction;

        inputHandler.OnUIInteractionPressed += NextDialogue;
    }


    private void OnDestroy()
    {
        if (inputHandler != null)
            inputHandler.OnUIInteractionPressed -= NextDialogue;
        if (dialogueManager == null)
            return;

        dialogueManager.ConversationStart -= OpenDialogue;
        dialogueManager.ShowLine -= DisplayLine;
        dialogueManager.ShowChoices -= DisplayChoices;
        dialogueManager.ConversationEnd -= CloseDialogue;

        nextButton.onClick.RemoveListener(NextDialogue);
    }


    //====================== 대화창 열고 닫기 =============================

    /// <summary>
    /// 대화 열기
    /// </summary>
    private void OpenDialogue()
    {
        speaker.text = string.Empty;
        sentence.text = string.Empty;
        nextButton.interactable = false;
        ClearChoices();

        if (playerInteraction != null)
        {
            playerInteraction.IsDetectionPaused = true;
            playerInteraction.ClearInteraction();
        }

        UIPanelManager.Instance.OpenUI(UIPanelType.Dialogue);
    }

    /// <summary>
    /// 대화 닫기
    /// </summary>
    private void CloseDialogue(DialogueEndReason reason)
    {
        ClearChoices();
        nextButton.interactable = false;
        if (playerInteraction != null)
            playerInteraction.IsDetectionPaused = false;
        UIPanelManager.Instance.CloseUI(UIPanelType.Dialogue);
    }

    /// <summary>닫기 요청</summary>
    public override void RequestClose()
    {
        if (dialogueManager.IsConversationActive)
            dialogueManager.CancelConversation();
        else
            base.RequestClose();
    }



    /// <summary>
    /// 대화 보여주기
    /// </summary>
    private void DisplayLine(DialogueLineNodeData data)
    {
        ClearChoices();

        speaker.text = data.SpeakerName;
        sentence.text = data.DialogueText;

        linePromptId = dialogueManager.CurrentPromptId;

        nextButton.interactable = dialogueManager.CanContinue;
    }

    /// <summary>
    /// 다음 대화로 넘기기
    /// </summary>
    private void NextDialogue()
    {
        if (!IsOpen || !nextButton.interactable)
            return;

        nextButton.interactable = false;
        dialogueManager.ContinueDialogue(linePromptId);
    }

    //============================= 선택지 관련 ===========================

    /// <summary>
    /// 선택지 보여주기
    /// </summary>
    private void DisplayChoices(IReadOnlyList<DialogueChoiceData> choices)
    {
        ClearChoices();
        nextButton.interactable = false;
        int promptId = dialogueManager.CurrentPromptId;

        for (int i = 0; i < choices.Count; i++)
        {
            if (i >= choicePool.Count)
                choicePool.Add(Instantiate(choicePrefab, choiceContent));

            DialogueChoiceData choice = choices[i];
            DialogueChoiceUI ui = choicePool[i];
            ui.Show(choice.ChoiceText, () =>
            {
                if (!dialogueManager.IsWaitingForChoice || dialogueManager.CurrentPromptId != promptId)
                    return;
                ClearChoices();
                dialogueManager.SelectChoice(promptId, choice);
            });
        }

        choicePanel.gameObject.SetActive(true);
    }

    /// <summary>
    /// 선택지 다 안보이게
    /// </summary>
    private void ClearChoices()
    {
        foreach (DialogueChoiceUI ui in choicePool)
        {
            ui.Hide();
        }
        choicePanel.gameObject.SetActive(false);
    }


}
