namespace Saga.Audio
{
    // the mixer's top-level groups; every source routes into one of these so a single volume moves them all
    public enum AudioBus { Master, Music, Sfx, Voice, Ui }
}
