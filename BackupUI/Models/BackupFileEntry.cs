using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SecureServerBackup.Models
{
	public class BackupFileEntry
	{
		public BackupFileEntry(string? relativePath, ulong size, uint attributes, bool isDirectory)
		{
			RelativePath = relativePath;
			Size = size;
			Attributes = attributes;
			IsDirectory = isDirectory;
		}	
		public string? RelativePath { get; set; } = string.Empty;

		public ulong Size { get; set; }

		public uint Attributes { get; set; }

		public bool IsDirectory { get; set; }
	}
}
