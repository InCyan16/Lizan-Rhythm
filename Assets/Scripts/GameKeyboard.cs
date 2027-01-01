using System;
using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// 游戏按键读取入口。Windows 打包版在窗口获得焦点时安装低级键盘钩子，截下 Alt，
/// 使 Alt+A 等组合不会触发其他应用的全局快捷键；Alt 的状态由钩子提供，其余按键仍走 Input。
/// 编辑器和其他平台直接使用 Input。
/// </summary>
[DefaultExecutionOrder(-1000)]
public class GameKeyboard : MonoBehaviour
{
    public static bool GetKey(KeyCode key)
    {
        int slot = SlotOf(key);
        return slot >= 0 && hookActive ? held[slot] : Input.GetKey(key);
    }

    public static bool GetKeyDown(KeyCode key)
    {
        int slot = SlotOf(key);
        return slot >= 0 && hookActive ? downThisFrame[slot] : Input.GetKeyDown(key);
    }

    public static bool GetKeyUp(KeyCode key)
    {
        int slot = SlotOf(key);
        return slot >= 0 && hookActive ? upThisFrame[slot] : Input.GetKeyUp(key);
    }

    private const int LeftAltSlot = 0;
    private const int RightAltSlot = 1;

    private static bool hookActive;
    private static readonly bool[] held = new bool[2];
    private static readonly bool[] downThisFrame = new bool[2];
    private static readonly bool[] upThisFrame = new bool[2];
    // 钩子回调与 Update 都在主线程执行；回调只累计事件，由 Update 换算为本帧的按下和松开。
    private static readonly int[] downEvents = new int[2];
    private static readonly int[] upEvents = new int[2];
    private static readonly int[] consumedDown = new int[2];
    private static readonly int[] consumedUp = new int[2];
    private static readonly bool[] hookHeld = new bool[2];

    private static int SlotOf(KeyCode key)
    {
        switch (key)
        {
            case KeyCode.LeftAlt: return LeftAltSlot;
            case KeyCode.RightAlt: return RightAltSlot;
            default: return -1;
        }
    }

    private void Update()
    {
        for (int i = 0; i < held.Length; i++)
        {
            downThisFrame[i] = downEvents[i] != consumedDown[i];
            upThisFrame[i] = upEvents[i] != consumedUp[i];
            consumedDown[i] = downEvents[i];
            consumedUp[i] = upEvents[i];
            held[i] = hookHeld[i] || (downThisFrame[i] && upThisFrame[i]);
        }
    }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const int VK_LMENU = 0xA4;
    private const int VK_RMENU = 0xA5;

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetModuleHandle(string lpModuleName);

    // 委托必须被持有，否则被 GC 回收后系统回调会崩溃。
    private static LowLevelKeyboardProc hookProc;
    private static IntPtr hookHandle = IntPtr.Zero;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        GameObject host = new GameObject("Game Keyboard") { hideFlags = HideFlags.HideInHierarchy };
        DontDestroyOnLoad(host);
        host.AddComponent<GameKeyboard>();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (focused)
            InstallHook();
        else
            RemoveHook();
    }

    private void OnDestroy()
    {
        RemoveHook();
    }

    private static void InstallHook()
    {
        if (hookHandle != IntPtr.Zero)
            return;
        hookProc = HookCallback;
        hookHandle = SetWindowsHookEx(WH_KEYBOARD_LL, hookProc, GetModuleHandle(null), 0);
        hookActive = hookHandle != IntPtr.Zero;
        if (!hookActive)
            Debug.LogWarning($"GameKeyboard: 键盘钩子安装失败 (Win32 错误 {Marshal.GetLastWin32Error()})，Alt 改用 Input 读取。");
    }

    private static void RemoveHook()
    {
        if (hookHandle != IntPtr.Zero)
            UnhookWindowsHookEx(hookHandle);
        hookHandle = IntPtr.Zero;
        hookActive = false;
        // 失去焦点时松开的 Alt 不会再经过钩子，避免状态卡在按下。
        for (int i = 0; i < hookHeld.Length; i++)
        {
            if (hookHeld[i])
                upEvents[i]++;
            hookHeld[i] = false;
        }
    }

    private static IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int vkCode = Marshal.ReadInt32(lParam);
            int slot = vkCode == VK_LMENU ? LeftAltSlot : vkCode == VK_RMENU ? RightAltSlot : -1;
            if (slot >= 0)
            {
                int message = wParam.ToInt32();
                if (message == WM_KEYDOWN || message == WM_SYSKEYDOWN)
                {
                    if (!hookHeld[slot])
                        downEvents[slot]++;
                    hookHeld[slot] = true;
                }
                else if (message == WM_KEYUP || message == WM_SYSKEYUP)
                {
                    if (hookHeld[slot])
                        upEvents[slot]++;
                    hookHeld[slot] = false;
                }
                // 返回非零值吞掉按键：系统和其他应用都看不到这次 Alt。
                return (IntPtr)1;
            }
        }
        return CallNextHookEx(hookHandle, nCode, wParam, lParam);
    }
#endif
}
