namespace ScrapBreaker
{
    public enum PlayMode { Walk, Drive, Shop, Draft, Pause, Victory }

    public sealed class PlayerStateMachine
    {
        public PlayMode Mode { get; private set; }
        public bool Driving { get; private set; }
        public bool Interactive => Mode == PlayMode.Walk || Mode == PlayMode.Drive;

        public void SetVehicle(bool driving)
        {
            Driving = driving;
            Resume();
        }

        public void Resume() => Mode = Driving ? PlayMode.Drive : PlayMode.Walk;
        public void Show(PlayMode panel) => Mode = panel;
    }
}
