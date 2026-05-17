using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SyncCity.Core
{
    public static class WctApi
    {
        private const int WCT_MAX_NODE_COUNT = 16;
        private const int WCTP_GETINFO_ALL_FLAGS = 7;

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern IntPtr OpenThreadWaitChainSession(int Flags, IntPtr callback);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern void CloseThreadWaitChainSession(IntPtr WctHandle);

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetThreadWaitChain(
            IntPtr WctHandle,
            IntPtr Context,
            uint Flags,
            uint ThreadId,
            ref int NodeCount,
            [Out] WAITCHAIN_NODE_INFO[] NodeInfoArray,
            out int IsCycle);

        public enum WCT_OBJECT_TYPE
        {
            WctCriticalSectionType = 1,
            WctSendMessageType,
            WctMutexType,
            WctAlpcType,
            WctComType,
            WctThreadWaitType,
            WctProcessWaitType,
            WctThreadType,
            WctComActivationType,
            WctUnknownType
        }

        public enum WCT_OBJECT_STATUS
        {
            WctStatusNoAccess = 1,
            WctStatusRunning,
            WctStatusBlocked,
            WctStatusPidOnly,
            WctStatusPidOnlyRpcss,
            WctStatusOwned,
            WctStatusNotOwned,
            WctStatusAbandoned,
            WctStatusUnknown,
            WctStatusError
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct WAITCHAIN_NODE_INFO
        {
            public WCT_OBJECT_TYPE ObjectType;
            public WCT_OBJECT_STATUS ObjectStatus;
            public NodeUnion Union;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct NodeUnion
        {
            [FieldOffset(0)]
            public LockObject LockObject;

            [FieldOffset(0)]
            public ThreadObject ThreadObject;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public unsafe struct LockObject
        {
            public fixed char ObjectName[128];
            public long Timeout;
            public int Alertable;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct ThreadObject
        {
            public int ProcessId;
            public int ThreadId;
            public int WaitTime;
            public int ContextSwitches;
        }

        public class WaitNode
        {
            public WCT_OBJECT_TYPE Type { get; set; }
            public WCT_OBJECT_STATUS Status { get; set; }
            public int ThreadId { get; set; }
            public int ProcessId { get; set; }
            public string ObjectName { get; set; }
            
            // Pointer or hash for the object if name is empty
            public string ObjectKey { get; set; }
        }

        public class ThreadWaitInfo
        {
            public int ThreadId { get; set; }
            public bool IsDeadlocked { get; set; }
            public List<WaitNode> Nodes { get; set; } = new List<WaitNode>();
        }

        public static List<ThreadWaitInfo> AnalyzeProcess(int processId)
        {
            var results = new List<ThreadWaitInfo>();
            IntPtr session = OpenThreadWaitChainSession(0, IntPtr.Zero);
            if (session == IntPtr.Zero) return results;

            try
            {
                Process proc = Process.GetProcessById(processId);
                foreach (ProcessThread thread in proc.Threads)
                {
                    int nodeCount = WCT_MAX_NODE_COUNT;
                    var nodeInfoArray = new WAITCHAIN_NODE_INFO[WCT_MAX_NODE_COUNT];
                    int isCycle = 0;

                    bool ok = GetThreadWaitChain(session, IntPtr.Zero, WCTP_GETINFO_ALL_FLAGS, (uint)thread.Id, ref nodeCount, nodeInfoArray, out isCycle);
                    if (ok && nodeCount > 0)
                    {
                        var info = new ThreadWaitInfo
                        {
                            ThreadId = thread.Id,
                            IsDeadlocked = isCycle != 0
                        };

                        for (int i = 0; i < nodeCount; i++)
                        {
                            var rawNode = nodeInfoArray[i];
                            var node = new WaitNode
                            {
                                Type = rawNode.ObjectType,
                                Status = rawNode.ObjectStatus
                            };

                            if (rawNode.ObjectType == WCT_OBJECT_TYPE.WctThreadType)
                            {
                                node.ProcessId = rawNode.Union.ThreadObject.ProcessId;
                                node.ThreadId = rawNode.Union.ThreadObject.ThreadId;
                                node.ObjectKey = $"T_{node.ThreadId}";
                            }
                            else
                            {
                                // It's a lock object
                                node.ProcessId = processId;
                                unsafe
                                {
                                    node.ObjectName = new string(rawNode.Union.LockObject.ObjectName);
                                }
                                node.ObjectKey = string.IsNullOrEmpty(node.ObjectName) 
                                    ? $"Obj_{rawNode.ObjectType}_{i}" 
                                    : node.ObjectName;
                            }

                            info.Nodes.Add(node);
                        }
                        
                        // We only care if it's waiting on something or is deadlocked
                        // (Removed filter to allow rendering threads that are just blocked on UI or idle, 
                        // but actually we only want to render interesting waits)
                        if (info.Nodes.Count > 1 || info.IsDeadlocked)
                        {
                            results.Add(info);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error analyzing process {processId}: {ex.Message}");
            }
            finally
            {
                CloseThreadWaitChainSession(session);
            }

            return results;
        }
    }
}
