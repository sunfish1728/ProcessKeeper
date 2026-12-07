using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace ProcessKeeper.Core;

public sealed class ProcessTree
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct PROCESSENTRY32W
	{
		public uint dwSize;

		public uint cntUsage;

		public uint th32ProcessID;

		public nint th32DefaultHeapID;

		public uint th32ModuleID;

		public uint cntThreads;

		public uint th32ParentProcessID;

		public int pcPriClassBase;

		public uint dwFlags;

		[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
		public string szExeFile;
	}

	private readonly Dictionary<int, List<int>> _children = new Dictionary<int, List<int>>();

	private const uint TH32CS_SNAPPROCESS = 2u;

	public static ProcessTree Snapshot()
	{
		ProcessTree processTree = new ProcessTree();
		try
		{
			if (OperatingSystem.IsWindows())
			{
				processTree.FillWindows();
			}
			else if (OperatingSystem.IsLinux())
			{
				processTree.FillLinux();
			}
		}
		catch
		{
		}
		return processTree;
	}

	private void AddEdge(int parent, int child)
	{
		if (parent != child)
		{
			if (!_children.TryGetValue(parent, out List<int> value))
			{
				value = (_children[parent] = new List<int>());
			}
			value.Add(child);
		}
	}

	public List<int> GetDescendants(int pid)
	{
		List<int> list = new List<int>();
		HashSet<int> hashSet = new HashSet<int> { pid };
		Queue<int> queue = new Queue<int>();
		queue.Enqueue(pid);
		while (queue.Count > 0 && list.Count < 500)
		{
			int key = queue.Dequeue();
			if (!_children.TryGetValue(key, out List<int> value))
			{
				continue;
			}
			foreach (int item in value)
			{
				if (hashSet.Add(item))
				{
					list.Add(item);
					queue.Enqueue(item);
				}
			}
		}
		return list;
	}

	private void FillLinux()
	{
		foreach (string item in Directory.EnumerateDirectories("/proc"))
		{
			if (!int.TryParse(Path.GetFileName(item), out var result))
			{
				continue;
			}
			try
			{
				string text;
				int num = (text = File.ReadAllText(Path.Combine(item, "stat"))).LastIndexOf(')') + 2;
				if (int.TryParse(text.Substring(num, text.Length - num).Split(' ')[1], out var result2))
				{
					AddEdge(result2, result);
				}
			}
			catch
			{
			}
		}
	}

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern nint CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")]
	private static extern bool Process32First(nint hSnapshot, ref PROCESSENTRY32W lppe);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")]
	private static extern bool Process32Next(nint hSnapshot, ref PROCESSENTRY32W lppe);

	[DllImport("kernel32.dll")]
	private static extern bool CloseHandle(nint hObject);

	private void FillWindows()
	{
		nint num = CreateToolhelp32Snapshot(2u, 0u);
		if (num == IntPtr.Zero || num == new IntPtr(-1))
		{
			return;
		}
		try
		{
			PROCESSENTRY32W pROCESSENTRY32W = default(PROCESSENTRY32W);
			pROCESSENTRY32W.dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>();
			PROCESSENTRY32W lppe = pROCESSENTRY32W;
			if (Process32First(num, ref lppe))
			{
				do
				{
					AddEdge((int)lppe.th32ParentProcessID, (int)lppe.th32ProcessID);
				}
				while (Process32Next(num, ref lppe));
			}
		}
		finally
		{
			CloseHandle(num);
		}
	}

	public static bool IsPlausibleChild(Process parent, Process child)
	{
		try
		{
			return child.StartTime >= parent.StartTime.AddSeconds(-1.0);
		}
		catch
		{
			return true;
		}
	}
}
