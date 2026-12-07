using UnityEngine;

public enum ActionCommand { None, Attack, Guard, Dodge, Jump }

public class PlayerInputBuffer
{
    private ActionCommand command;
    private float expiresAt;

    public void Set(ActionCommand cmd)
    {
        command = cmd;
        expiresAt = Time.time + CombatSettings.Current.PlayerInputBufferTime;
    }

    public ActionCommand Read()
    {
        if (command != ActionCommand.None && Time.time <= expiresAt)
            return command;

        Clear();
        return ActionCommand.None;
    }

    public void Clear()
    {
        command = ActionCommand.None;
        expiresAt = 0f;
    }
}
