namespace TSSC.Unified.Services
{
    public class IstTimeProvider : TimeProvider
    {
        private static readonly TimeZoneInfo Ist =
            TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
        public override TimeZoneInfo LocalTimeZone => Ist;
    }
}
