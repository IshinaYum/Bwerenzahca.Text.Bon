using System.Runtime.Serialization;
using Bwerenzahca.Text.Bon;

namespace Bon.UsageExample;

/// <summary>
/// 対象のメンバーと名前を変える
/// </summary>
internal static partial class MemberExample {

	public static void Run() {
		var user = new User { Name = "Alice", Password = "secret" };
		Console.WriteLine(user.ToBonString(withSchema: true));  // <user_name@S>{"Alice"}
	}

	[ToBon(GenToBonString = true), FromBon]
	public partial class User {
		[DataMember(Name = "user_name")]  // BON でのフィールド名を指定する
		public string Name { get; set; } = "";

		[IgnoreDataMember]                // 対象から外す
		public string Password { get; set; } = "";
	}
}
