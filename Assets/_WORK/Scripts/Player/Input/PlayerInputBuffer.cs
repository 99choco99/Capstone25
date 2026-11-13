using UnityEngine;

public enum ActionCommand
{
    None,
    Attack,
    Guard,
    Dodge,
    Jump
}

public class PlayerInputBuffer
{
    private struct BufferedInput
    {
        public ActionCommand Command;
        public float ExpiresAt;

        public bool IsValid => Command != ActionCommand.None && Time.time <= ExpiresAt;
    }

    private BufferedInput bufferedInput;

    public void SetBufferedCommand(ActionCommand cmd)
    {
        bufferedInput = new BufferedInput
        {
            Command = cmd,
            ExpiresAt = Time.time + CombatSettings.Current.PlayerInputBufferTime
        };
    }

    /// <summary>
    /// 버퍼값 읽기만
    /// </summary>
    public ActionCommand ReadBufferedCommand()
    {
        if (bufferedInput.IsValid)
            return bufferedInput.Command;

        Clear();
        return ActionCommand.None;
    }

    public void Clear()
    {
        bufferedInput = default;
    }
}
