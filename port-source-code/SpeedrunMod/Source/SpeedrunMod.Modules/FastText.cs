using System;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using JetBrains.Annotations;
using On;
using TMPro;
using UnityEngine;
using Vasi;

namespace SpeedrunMod.Modules;

[UsedImplicitly]
public class FastText : FauxMod
{
    public override void Initialize()
    {
        Unload();
        On.DialogueBox.ShowNextChar += OnNextChar;
        On.PlayMakerFSM.OnEnable += ModifyDialogueAndUiTextFsm;
    }

    public override void Unload()
    {
        On.DialogueBox.ShowNextChar -= OnNextChar;
        On.PlayMakerFSM.OnEnable -= ModifyDialogueAndUiTextFsm;
    }

    /// <summary>
    /// Auto-skips dialogue typewriter progression on the very first character tick
    /// AND calls orig(self) so DialogueBox.ShowNextChar() sees maxVisibleCharacters > lastCharacterIndex,
    /// immediately invokes StopTypewriter(), cancels repeating ShowNextChar, and fires "PAGE_END"
    /// to "Dialogue Page Control" on frame 1 so NPC dialogues never hang or softlock.
    /// </summary>
    private static void OnNextChar(On.DialogueBox.orig_ShowNextChar orig, global::DialogueBox self)
    {
        try
        {
            if (self != null)
            {
                TextMeshPro textMesh = Mirror.GetField<global::DialogueBox, TextMeshPro>(self, "textMesh");
                if (textMesh != null)
                {
                    if (textMesh.textInfo == null || textMesh.textInfo.pageInfo == null)
                    {
                        textMesh.ForceMeshUpdate();
                    }

                    if (textMesh.textInfo != null && textMesh.textInfo.pageInfo != null)
                    {
                        int pageIndex = self.currentPage - 1;
                        if (pageIndex >= 0 && pageIndex < textMesh.textInfo.pageInfo.Length)
                        {
                            int lastChar = textMesh.textInfo.pageInfo[pageIndex].lastCharacterIndex;
                            if (lastChar >= 0)
                            {
                                ((TMP_Text)textMesh).maxVisibleCharacters = lastChar + 1;
                            }
                            else
                            {
                                ((TMP_Text)textMesh).maxVisibleCharacters = 99999;
                            }
                        }
                        else
                        {
                            ((TMP_Text)textMesh).maxVisibleCharacters = 99999;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:FastText] OnNextChar error: {ex.Message}");
        }

        orig.Invoke(self);
    }

    private static void ModifyDialogueAndUiTextFsm(On.PlayMakerFSM.orig_OnEnable orig, global::PlayMakerFSM self)
    {
        try
        {
            if (self != null && self.FsmName == "Dialogue Page Control")
            {
                FsmState stopPause = FsmUtil.GetState(self, "Stop Pause");
                if (stopPause != null && stopPause.Actions != null)
                {
                    foreach (FsmStateAction act in stopPause.Actions)
                    {
                        if (act is Wait wait && wait.time != null)
                        {
                            wait.time.Value = 0f;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Modding.Logger.LogWarn($"[SpeedrunMod:FastText] ModifyDialogueAndUiTextFsm pre-error: {ex.Message}");
        }

        orig.Invoke(self);

        try
        {
            if (self != null && self.gameObject != null)
            {
                TextMeshPro tmp = self.gameObject.GetComponent<TextMeshPro>();
                if (tmp != null && !string.IsNullOrEmpty(tmp.text) && tmp.text.StartsWith("#!name", StringComparison.OrdinalIgnoreCase))
                {
                    SetTextMeshProGameText gameText = self.gameObject.GetComponent<SetTextMeshProGameText>();
                    if (gameText == null)
                    {
                        tmp.text = string.Empty;
                    }
                }
            }
        }
        catch
        {
        }
    }
}
