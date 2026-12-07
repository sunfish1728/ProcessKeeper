using System;
using System.Security.Cryptography;
using System.Text;

namespace ProcessKeeper.Linux;

internal static class PasswordHash
{
	public static string Create(string password)
	{
		byte[] bytes = RandomNumberGenerator.GetBytes(16);
		byte[] inArray = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), bytes, 100000, HashAlgorithmName.SHA256, 32);
		return "pbkdf2$100000$" + Convert.ToBase64String(bytes) + "$" + Convert.ToBase64String(inArray);
	}

	public static bool Verify(string password, string stored)
	{
		try
		{
			string[] array = stored.Split('$');
			if (array.Length != 4 || array[0] != "pbkdf2")
			{
				return false;
			}
			int iterations = int.Parse(array[1]);
			byte[] salt = Convert.FromBase64String(array[2]);
			byte[] array2 = Convert.FromBase64String(array[3]);
			byte[] array3 = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, array2.Length);
			return CryptographicOperations.FixedTimeEquals(array3, array2);
		}
		catch
		{
			return false;
		}
	}
}
