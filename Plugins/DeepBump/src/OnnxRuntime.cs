// GL Map Packer DeepBump plug-in. Copyright (C) 2026 Giacomo Liberio. GPL-3.0-or-later, see LICENSE.txt.

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace GLMapPacker.DeepBumpPlugin;

// Minimal binding to the ONNX Runtime C API (onnxruntime.dll, MIT licence), enough to run a model with
// one float input and one float output on the CPU. The C API is a table of function pointers; the
// indices below are its stable slots (new versions only append).
public static class OnnxRuntime
{
	private const int SlotGetErrorMessage = 2;

	private const int SlotCreateEnv = 3;

	private const int SlotDisableTelemetry = 6;

	private const int SlotCreateSession = 7;

	private const int SlotRun = 9;

	private const int SlotCreateSessionOptions = 10;

	private const int SlotSetGraphOptimization = 23;

	private const int SlotCreateTensorWithData = 49;

	private const int SlotGetTensorMutableData = 51;

	private const int SlotCreateCpuMemoryInfo = 69;

	private const int SlotReleaseStatus = 93;

	private const int SlotReleaseValue = 96;

	private const int SlotReleaseSessionOptions = 100;

	// Every function used here exists since the first C API version; asking for an old one keeps
	// newer and older runtimes working.
	private const uint ApiVersion = 11;

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr GetApiFn(uint version);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr GetErrorMessageFn(IntPtr status);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr CreateEnvFn(int logLevel, IntPtr logId, out IntPtr env);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr EnvFn(IntPtr env);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr CreateSessionFn(IntPtr env, IntPtr path, IntPtr options, out IntPtr session);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr RunFn(IntPtr session, IntPtr runOptions, IntPtr[] inputNames, IntPtr[] inputs, UIntPtr inputCount, IntPtr[] outputNames, UIntPtr outputCount, IntPtr[] outputs);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr CreateSessionOptionsFn(out IntPtr options);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr SetGraphOptimizationFn(IntPtr options, int level);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr CreateTensorWithDataFn(IntPtr memoryInfo, IntPtr data, UIntPtr byteLength, long[] shape, UIntPtr shapeLength, int elementType, out IntPtr value);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr GetTensorMutableDataFn(IntPtr value, out IntPtr data);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate IntPtr CreateCpuMemoryInfoFn(int allocatorType, int memoryType, out IntPtr info);

	[UnmanagedFunctionPointer(CallingConvention.Winapi)]
	private delegate void ReleaseFn(IntPtr handle);

	[DllImport("onnxruntime", CallingConvention = CallingConvention.Winapi)]
	private static extern IntPtr OrtGetApiBase();

	[DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr LoadLibrary(string path);

	private static readonly object gate = new object();

	private static IntPtr api;

	private static IntPtr env;

	private static IntPtr cpuMemory;

	private static readonly Dictionary<string, IntPtr> sessions = new Dictionary<string, IntPtr>(StringComparer.OrdinalIgnoreCase);

	private static bool IsWindows => Environment.OSVersion.Platform == PlatformID.Win32NT;

	// Where onnxruntime.dll is looked for: next to the plug-in exe, then the models folder.
	public static string FindLibrary()
	{
		if (!IsWindows)
		{
			return "";
		}
		foreach (string dir in new string[2] { AppDomain.CurrentDomain.BaseDirectory, DeepBump.Folder })
		{
			string p = Path.Combine(dir, "onnxruntime.dll");
			if (File.Exists(p))
			{
				return p;
			}
		}
		return null;
	}

	public static bool IsAvailable => FindLibrary() != null;

	private static T Fn<T>(int slot) where T : class
	{
		IntPtr p = Marshal.ReadIntPtr(api, slot * IntPtr.Size);
		return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
	}

	private static void Check(IntPtr status)
	{
		if (status == IntPtr.Zero)
		{
			return;
		}
		string message = Marshal.PtrToStringAnsi(Fn<GetErrorMessageFn>(SlotGetErrorMessage)(status));
		Fn<ReleaseFn>(SlotReleaseStatus)(status);
		throw new InvalidOperationException("ONNX Runtime: " + message);
	}

	private static void EnsureInitialized()
	{
		if (api != IntPtr.Zero)
		{
			return;
		}
		string lib = FindLibrary();
		if (lib == null)
		{
			throw new FileNotFoundException("onnxruntime.dll is missing. It ships next to GLMapPacker.DeepBump.exe in the DeepBump folder; copy it back there.");
		}
		if (IntPtr.Size != 8)
		{
			throw new PlatformNotSupportedException("The AI tools need the 64-bit version of Windows.");
		}
		if (lib.Length > 0 && LoadLibrary(lib) == IntPtr.Zero)
		{
			throw new InvalidOperationException("Couldn't load " + lib + " (error " + Marshal.GetLastWin32Error() + ").");
		}
		IntPtr apiBase = OrtGetApiBase();
		GetApiFn getApi = (GetApiFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(apiBase), typeof(GetApiFn));
		IntPtr table = getApi(ApiVersion);
		if (table == IntPtr.Zero)
		{
			throw new InvalidOperationException("This onnxruntime.dll is too old.");
		}
		api = table;
		IntPtr id = Marshal.StringToHGlobalAnsi("GLMapPacker");
		try
		{
			// Warning level (2): errors still come back through the status codes.
			Check(Fn<CreateEnvFn>(SlotCreateEnv)(2, id, out env));
		}
		finally
		{
			Marshal.FreeHGlobal(id);
		}
		Fn<EnvFn>(SlotDisableTelemetry)(env);
		// Device allocator (0), default memory type (0).
		Check(Fn<CreateCpuMemoryInfoFn>(SlotCreateCpuMemoryInfo)(0, 0, out cpuMemory));
	}

	private static IntPtr Session(string modelPath)
	{
		if (sessions.TryGetValue(modelPath, out IntPtr s))
		{
			return s;
		}
		Check(Fn<CreateSessionOptionsFn>(SlotCreateSessionOptions)(out IntPtr options));
		// Model paths are UTF-16 on Windows and UTF-8 elsewhere.
		IntPtr path = IsWindows ? Marshal.StringToHGlobalUni(modelPath) : Marshal.StringToHGlobalAnsi(modelPath);
		try
		{
			Check(Fn<SetGraphOptimizationFn>(SlotSetGraphOptimization)(options, 99));
			Check(Fn<CreateSessionFn>(SlotCreateSession)(env, path, options, out s));
		}
		finally
		{
			Marshal.FreeHGlobal(path);
			Fn<ReleaseFn>(SlotReleaseSessionOptions)(options);
		}
		sessions[modelPath] = s;
		return s;
	}

	// Runs the model on one float tensor and copies the float output into result (its length must match).
	public static void Run(string modelPath, string inputName, float[] input, long[] shape, string outputName, float[] result)
	{
		IntPtr session;
		lock (gate)
		{
			EnsureInitialized();
			session = Session(modelPath);
		}
		GCHandle pin = GCHandle.Alloc(input, GCHandleType.Pinned);
		IntPtr inName = Marshal.StringToHGlobalAnsi(inputName);
		IntPtr outName = Marshal.StringToHGlobalAnsi(outputName);
		IntPtr tensor = IntPtr.Zero;
		IntPtr[] outputs = new IntPtr[1];
		try
		{
			// Element type 1 = float.
			Check(Fn<CreateTensorWithDataFn>(SlotCreateTensorWithData)(cpuMemory, pin.AddrOfPinnedObject(), (UIntPtr)(ulong)(input.Length * 4), shape, (UIntPtr)(ulong)shape.Length, 1, out tensor));
			Check(Fn<RunFn>(SlotRun)(session, IntPtr.Zero, new IntPtr[1] { inName }, new IntPtr[1] { tensor }, (UIntPtr)1u, new IntPtr[1] { outName }, (UIntPtr)1u, outputs));
			Check(Fn<GetTensorMutableDataFn>(SlotGetTensorMutableData)(outputs[0], out IntPtr data));
			Marshal.Copy(data, result, 0, result.Length);
		}
		finally
		{
			if (outputs[0] != IntPtr.Zero)
			{
				Fn<ReleaseFn>(SlotReleaseValue)(outputs[0]);
			}
			if (tensor != IntPtr.Zero)
			{
				Fn<ReleaseFn>(SlotReleaseValue)(tensor);
			}
			Marshal.FreeHGlobal(inName);
			Marshal.FreeHGlobal(outName);
			pin.Free();
		}
	}
}
