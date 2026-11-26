using System.IO;
using System.Text;

namespace Saga.Gameplay
{
    public static class AtomicFile
    {
        // throws like File.WriteAllText; callers decide how loudly a failed write should complain
        public static void Write(string path, string contents) => Write(path, Encoding.UTF8.GetBytes(contents));

        public static void Write(string path, byte[] contents)
        {
            string temporaryPath = path + ".tmp";
            File.WriteAllBytes(temporaryPath, contents);
            // swapped in whole by the OS: a crash mid-write leaves the previous file intact instead of half of one
            if (File.Exists(path)) File.Replace(temporaryPath, path, null);
            else File.Move(temporaryPath, path);
        }
    }
}
