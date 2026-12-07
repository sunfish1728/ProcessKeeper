using System;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using ProcessKeeper.Core;
using ProcessKeeper.Linux;
using ProcessKeeper.Linux.Gui;

internal class Program
{
	private static async Task<int> Main(string[] args)
	{
		Console.OutputEncoding = Encoding.UTF8;
		Args args2 = Args.Parse(args);
		string dataDir = Paths.ResolveDataDir(args2.Get("data"));
		try
		{
			int result;
			switch (args2.Command)
			{
			case "run":
				result = await Daemon.Run(dataDir, args2);
				break;
			case "gui":
			case "desktop":
				result = GuiEntry.Run(dataDir, Array.Empty<string>());
				break;
			case "status":
			case "ls":
			case "list":
				result = await Cli.Status(dataDir);
				break;
			case "restart":
			case "stop":
			case "start":
				result = await Cli.Control(dataDir, args2);
				break;
			case "log":
			case "logs":
				result = await Cli.Logs(dataDir, args2);
				break;
			case "events":
				result = await Cli.Events(dataDir, args2);
				break;
			case "add":
				result = await Cli.Add(dataDir, args2);
				break;
			case "remove":
			case "delete":
			case "rm":
				result = await Cli.Remove(dataDir, args2);
				break;
			case "url":
			case "open":
				result = Cli.Open(dataDir, args2.Has("start"));
				break;
			case "passwd":
			case "password":
				result = await Cli.Passwd(dataDir);
				break;
			case "install-service":
				result = Cli.InstallService(dataDir, args2);
				break;
			case "uninstall-service":
				result = Cli.UninstallService(args2);
				break;
			case "print-service":
				result = Cli.Print(Systemd.BuildUnit(args2.Has("system"), dataDir, new ConfigStore(dataDir).Load().StopAllOnExit, args2.Get("user")));
				break;
			case "version":
			case "-v":
			case "--version":
				result = Cli.Print("ProcessKeeper " + Paths.Version);
				break;
			case "--help":
			case "-h":
			case "help":
				result = Cli.Help();
				break;
			default:
				result = Cli.Fail("不認得的指令：" + args2.Command + "\n輸入 processkeeper help 查看用法。");
				break;
			}
			return result;
		}
		catch (CliException ex)
		{
			Console.Error.WriteLine(Term.Red("錯誤：") + ex.Message);
			return 1;
		}
	}
}
