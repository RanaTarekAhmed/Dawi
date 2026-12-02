namespace Dawi.Services
{
    public static class GeoHelper
    {
        public const double DefaultCairoLat = 30.0444;
        public const double DefaultCairoLng = 31.2357;

        private const double EarthRadiusKm = 6371.0;

        /// <summary>
        /// Computes great-circle Haversine distance in kilometers between two WGS84 coordinates.
        /// </summary>
        public static double CalculateDistanceKm(double lat1, double lon1, double lat2, double lon2)
        {
            var dLat = DegreesToRadians(lat2 - lat1);
            var dLon = DegreesToRadians(lon2 - lon1);

            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
                  + Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2))
                  * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return Math.Round(EarthRadiusKm * c, 2);
        }

        private static double DegreesToRadians(double degrees) => degrees * (Math.PI / 180.0);
    }
}
