using Microsoft.AspNetCore.Identity;

namespace TruckYard.Security;

public sealed class YardUser : IdentityUser
{
    public string Role { get; set; } = Roles.Manager;
    public bool Active { get; set; } = true;
}

public static class Roles
{
    public const string Admin = "Administrador";
    public const string Operator = "Operador";
    public const string Manager = "Gestor";
    public const string Operations = Admin + "," + Operator;

    public static bool IsValid(string role) => role is Admin or Operator or Manager;
}
