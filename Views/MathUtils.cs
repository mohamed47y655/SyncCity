using System.Windows;
using System.Windows.Media.Media3D;

namespace SyncCity.Views
{
    internal static class MathUtils
    {
        public static Point ProjectToScreen(Point3D worldPoint, PerspectiveCamera camera, double viewportWidth, double viewportHeight)
        {
            var lookDirection = camera.LookDirection;
            lookDirection.Normalize();

            var up = camera.UpDirection;
            var right = Vector3D.CrossProduct(lookDirection, up);
            right.Normalize();
            up = Vector3D.CrossProduct(right, lookDirection);

            Vector3D delta = worldPoint - camera.Position;
            double viewX = Vector3D.DotProduct(right, delta);
            double viewY = Vector3D.DotProduct(up, delta);
            double viewZ = Vector3D.DotProduct(lookDirection, delta);

            if (viewZ <= 0.001)
            {
                return new Point(double.NegativeInfinity, double.NegativeInfinity);
            }

            double halfAngleRadians = camera.FieldOfView * 0.5 * Math.PI / 180.0;
            double tangent = Math.Tan(halfAngleRadians);
            double aspectRatio = viewportWidth / Math.Max(viewportHeight, 1.0);

            double ndcX = viewX / (viewZ * tangent * aspectRatio);
            double ndcY = -viewY / (viewZ * tangent);

            return new Point(
                (ndcX + 1.0) * 0.5 * viewportWidth,
                (ndcY + 1.0) * 0.5 * viewportHeight);
        }
    }
}
