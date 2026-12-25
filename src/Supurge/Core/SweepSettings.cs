namespace Supurge.Core
{
    public sealed class SweepSettings
    {
        public string Root { get; set; } = "";
        /// <summary>Açıkken klasörler geri alınabilir; yer, kutu boşaltılınca açılır.</summary>
        public bool Recycle { get; set; } = true;
    }
}
