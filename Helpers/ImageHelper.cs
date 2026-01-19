using System.IO;

namespace Mini_Project.Helpers
{
    public static class ImageHelper
    {
        public static string ConvertToWebPath(string imagePath)
        {
            if (string.IsNullOrEmpty(imagePath))
                return "/images/default-product.png";

            // If it's already a web path
            if (imagePath.StartsWith("http") || imagePath.StartsWith("/"))
                return imagePath;

            // If it's a local file path, extract filename
            if (imagePath.Contains("\\"))
            {
                var fileName = Path.GetFileName(imagePath);
                return $"~/images/{fileName}";
            }

            // Remove any leading ~ or /
            return imagePath.StartsWith("~") ? imagePath : $"/{imagePath.TrimStart('/')}";
        }
    }
}