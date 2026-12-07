using System;
using System.Runtime.InteropServices;

internal static class PrintQueueCleanup
{
    private const int InsufficientBuffer = 122;
    private const int InvalidParameter = 87; // The spooler can remove a job before SetJob runs.
    private const uint DeleteJob = 5;

    internal static bool CancelBatch(string printer, string batchPrefix)
    {
        IntPtr queue;
        if (string.IsNullOrEmpty(batchPrefix) || !OpenPrinter(printer, out queue, IntPtr.Zero))
            return false;

        try
        {
            uint bytes;
            uint jobs;
            if (EnumJobs(queue, 0, uint.MaxValue, 1, IntPtr.Zero, 0, out bytes, out jobs))
                return true;

            if (Marshal.GetLastWin32Error() != InsufficientBuffer)
                return false;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                int bufferSize = checked((int)bytes);
                IntPtr buffer = Marshal.AllocHGlobal(bufferSize);
                try
                {
                    bool listed = EnumJobs(queue, 0, uint.MaxValue, 1, buffer, (uint)bufferSize, out bytes, out jobs);
                    int error = Marshal.GetLastWin32Error();
                    if (listed)
                        return DeleteMatchingJobs(queue, buffer, jobs, batchPrefix);
                    if (error != InsufficientBuffer)
                        return false;
                }
                finally
                {
                    Marshal.FreeHGlobal(buffer);
                }
            }
            return false;
        }
        finally
        {
            ClosePrinter(queue);
        }
    }

    private static bool DeleteMatchingJobs(IntPtr queue, IntPtr buffer, uint jobs, string batchPrefix)
    {
        bool success = true;
        int stride = Marshal.SizeOf(typeof(JobInfo));
        for (int index = 0; index < jobs; index++)
        {
            var job = (JobInfo)Marshal.PtrToStructure(IntPtr.Add(buffer, index * stride), typeof(JobInfo));
            string document = Marshal.PtrToStringUni(job.Document);
            if (document != null && document.StartsWith(batchPrefix, StringComparison.Ordinal) &&
                !SetJob(queue, job.Id, 0, IntPtr.Zero, DeleteJob) && Marshal.GetLastWin32Error() != InvalidParameter)
                success = false;
        }
        return success;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobInfo
    {
        public uint Id;
        public IntPtr PrinterName, MachineName, UserName, Document, DataType, StatusText;
        public uint Status, Priority, Position, TotalPages, PagesPrinted;
        // SYSTEMTIME is eight consecutive 16-bit fields (16 bytes).
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
    }

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool OpenPrinter(string name, out IntPtr printer, IntPtr defaults);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool EnumJobs(IntPtr printer, uint first, uint count, uint level, IntPtr buffer,
        uint bufferSize, out uint bytesNeeded, out uint jobsReturned);

    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetJob(IntPtr printer, uint id, uint level, IntPtr jobInfo, uint command);

    [DllImport("winspool.drv")]
    private static extern bool ClosePrinter(IntPtr printer);
}
