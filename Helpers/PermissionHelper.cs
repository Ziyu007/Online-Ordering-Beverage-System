// Create a new file: PermissionsHelper.cs
namespace Mini_Project.Models
{
    public static class PermissionsHelper
    {
        public static bool HasPermission(Staff staff, Permission permission)
        {
            if (staff == null || string.IsNullOrEmpty(staff.Permissions))
                return false;

            var permissionString = permission.ToString();
            var staffPermissions = staff.Permissions.Split(',', StringSplitOptions.RemoveEmptyEntries);

            return staffPermissions.Contains(permissionString);
        }

        public static bool HasAnyPermission(Staff staff, params Permission[] permissions)
        {
            if (staff == null || string.IsNullOrEmpty(staff.Permissions))
                return false;

            var staffPermissions = staff.Permissions.Split(',', StringSplitOptions.RemoveEmptyEntries);

            foreach (var permission in permissions)
            {
                if (staffPermissions.Contains(permission.ToString()))
                    return true;
            }

            return false;
        }

        public static bool HasAllPermissions(Staff staff, params Permission[] permissions)
        {
            if (staff == null || string.IsNullOrEmpty(staff.Permissions))
                return false;

            var staffPermissions = staff.Permissions.Split(',', StringSplitOptions.RemoveEmptyEntries);

            foreach (var permission in permissions)
            {
                if (!staffPermissions.Contains(permission.ToString()))
                    return false;
            }

            return true;
        }

        public static string[] GetPermissionList(Staff staff)
        {
            if (staff == null || string.IsNullOrEmpty(staff.Permissions))
                return Array.Empty<string>();

            return staff.Permissions.Split(',', StringSplitOptions.RemoveEmptyEntries);
        }
    }
}