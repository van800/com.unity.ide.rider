using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using Packages.Rider.Editor.ProjectGeneration;
using Packages.Rider.Editor.Util;

namespace Packages.Rider.Editor.Tests
{
    public class MockFileIO : IFileIO
    {
        Dictionary<string, string> fileToContent = new Dictionary<string, string>();
        Dictionary<string, int> openReaderCounts = new Dictionary<string, int>();
        public int WriteTimes { get; private set; }
        public int ReadTimes { get; private set; }
        public int ExistTimes { get; private set; }

        public bool Exists(string path)
        {
            ++ExistTimes;
            return fileToContent.ContainsKey(path);
        }

        public TextReader GetReader(string path)
        {
            var reader = new TrackedStringReader(fileToContent[path], () => --openReaderCounts[path]);
            openReaderCounts[path] = openReaderCounts.TryGetValue(path, out var count) ? count + 1 : 1;
            return reader;
        }

        public string ReadAllText(string path)
        {
            ++ReadTimes;
            return fileToContent[path];
        }

        public void WriteAllText(string path, string content)
        {
            ++WriteTimes;
            var utf8 = Encoding.UTF8;
            byte[] utfBytes = utf8.GetBytes(content);
            fileToContent[path] = utf8.GetString(utfBytes, 0, utfBytes.Length);
        }

        public string EscapedRelativePathFor(string file, string rootDirectoryFullPath)
        {
            return file.NormalizePath().StartsWith($"{rootDirectoryFullPath}{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                ? file.Substring(rootDirectoryFullPath.Length + 1)
                : file;
        }

        public void DeleteFile(string fileName)
        {
            if (!fileToContent.ContainsKey(fileName))
            {
                throw new Exception($"{fileName}: has not been created.");
            }

            // Windows does not allow deleting a file that is still open
            if (openReaderCounts.TryGetValue(fileName, out var count) && count > 0)
            {
                throw new IOException($"{fileName}: is still open for reading.");
            }

            fileToContent.Remove(fileName);
        }

        class TrackedStringReader : StringReader
        {
            readonly Action m_OnClose;
            bool m_Closed;

            public TrackedStringReader(string content, Action onClose)
                : base(content)
            {
                m_OnClose = onClose;
            }

            protected override void Dispose(bool disposing)
            {
                if (!m_Closed)
                {
                    m_Closed = true;
                    m_OnClose();
                }
                base.Dispose(disposing);
            }
        }
    }

    public class MockFileIOTests
    {
        MockFileIO m_FileIo;

        [SetUp]
        public void SetUp()
        {
            m_FileIo = new MockFileIO();
        }

        [Test]
        public void WhenWrite_Exists()
        {
            var fileName = "fileName";
            m_FileIo.WriteAllText(fileName, "");
            Assert.True(m_FileIo.Exists(fileName));
        }

        [Test]
        public void BeforeWrite_DoesNotExist()
        {
            var fileName = "fileName";
            Assert.False(m_FileIo.Exists(fileName));
        }

        [Test]
        public void WhenWrite_CanRead()
        {
            var fileName = "fileName";
            var content = "content";
            m_FileIo.WriteAllText(fileName, content);
            Assert.AreEqual(content, m_FileIo.ReadAllText(fileName));
        }

        [Test]
        public void WriteTwice_WillOverwriteContent()
        {
            var fileName = "fileName";
            var content = "content";
            var content2 = "content2";
            m_FileIo.WriteAllText(fileName, content);
            m_FileIo.WriteAllText(fileName, content2);
            Assert.AreEqual(content2, m_FileIo.ReadAllText(fileName));
        }

        [Test]
        public void WhenWrite_ThenDelete_FillDoesNotExist()
        {
            var fileName = "fileName";
            var content = "content";
            m_FileIo.WriteAllText(fileName, content);
            m_FileIo.DeleteFile(fileName);

            Assert.IsFalse(m_FileIo.Exists(fileName), "File Should not exist are deleting it");
        }

        [Test]
        public void BeforeWrite_IfDelete_ExceptionOccurs()
        {
            var fileName = "fileName";

            var exception = Assert.Throws<Exception>(() => m_FileIo.DeleteFile(fileName));

            StringAssert.AreEqualIgnoringCase($"{fileName}: has not been created.", exception.Message);
        }

        [Test]
        public void WhenReaderOpen_IfDelete_ExceptionOccurs()
        {
            var fileName = "fileName";
            m_FileIo.WriteAllText(fileName, "content");

            using (m_FileIo.GetReader(fileName))
            {
                Assert.Throws<IOException>(() => m_FileIo.DeleteFile(fileName));
            }

            Assert.IsTrue(m_FileIo.Exists(fileName), "File should still exist after a failed delete");
        }

        [Test]
        public void WhenReaderDisposed_ThenDelete_FileDoesNotExist()
        {
            var fileName = "fileName";
            m_FileIo.WriteAllText(fileName, "content");

            using (m_FileIo.GetReader(fileName))
            using (m_FileIo.GetReader(fileName))
            {
                // Only open and dispose the readers
            }
            m_FileIo.DeleteFile(fileName);

            Assert.IsFalse(m_FileIo.Exists(fileName), "File should not exist after all readers are disposed and it is deleted");
        }

        [Test]
        public void BeforeWrite_Read_CausesFailure()
        {
            var fileName = "fileName";
            Assert.Throws<KeyNotFoundException>(() => m_FileIo.ReadAllText(fileName));
        }

        [Test]
        public void CallingExist_IncreaseCounter()
        {
            m_FileIo.Exists("fileName");
            Assert.AreEqual(1, m_FileIo.ExistTimes);
            m_FileIo.Exists("fileName2");
            Assert.AreEqual(2, m_FileIo.ExistTimes);
        }

        [Test]
        public void CallingWrite_IncreaseCounter()
        {
            var fileName = "fileName";
            m_FileIo.WriteAllText(fileName, "");
            Assert.AreEqual(1, m_FileIo.WriteTimes);
            m_FileIo.WriteAllText(fileName, "");
            Assert.AreEqual(2, m_FileIo.WriteTimes);
        }

        [Test]
        public void CallingRead_IncreaseCounter()
        {
            var fileName = "fileName";
            m_FileIo.WriteAllText(fileName, "");
            m_FileIo.ReadAllText(fileName);
            Assert.AreEqual(1, m_FileIo.ReadTimes);
            m_FileIo.ReadAllText(fileName);
            Assert.AreEqual(2, m_FileIo.ReadTimes);
        }
    }
}
