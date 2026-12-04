using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace MechrevoKeyboardLighting;

internal static class OfficialKeyboardIsolation
{
	private sealed class MqttIdentityLease : IDisposable
	{
		private TcpClient client;

		private NetworkStream stream;

		public MqttIdentityLease()
		{
			client = new TcpClient();
			client.ReceiveTimeout = 3000;
			client.SendTimeout = 3000;
			client.Connect("127.0.0.1", 13688);
			stream = client.GetStream();
			byte[] array = new byte[10] { 0, 4, 77, 81, 84, 84, 4, 194, 0, 30 };
			byte[] array2 = Utf8Field("MyControlCenter");
			byte[] array3 = Utf8Field("MyControlCenterUser");
			byte[] array4 = Utf8Field("MyControlCenterPwd888881772688");
			int length = array.Length + array2.Length + array3.Length + array4.Length;
			stream.WriteByte(16);
			WriteRemainingLength(stream, length);
			stream.Write(array, 0, array.Length);
			stream.Write(array2, 0, array2.Length);
			stream.Write(array3, 0, array3.Length);
			stream.Write(array4, 0, array4.Length);
			stream.Flush();
			byte[] array5 = ReadExact(stream, 4);
			if (array5[0] != 32 || array5[1] != 2 || array5[3] != 0)
			{
				throw new IOException("官方桥接服务拒绝本地控制会话：" + BitConverter.ToString(array5));
			}
		}

		public void Dispose()
		{
			try
			{
				if (stream != null)
				{
					stream.WriteByte(224);
					stream.WriteByte(0);
					stream.Flush();
				}
			}
			catch
			{
			}
			if (stream != null)
			{
				stream.Dispose();
				stream = null;
			}
			if (client != null)
			{
				client.Close();
				client = null;
			}
		}
	}

	private const string ClientId = "MyControlCenter";

	private const string UserName = "MyControlCenterUser";

	private const string Password = "MyControlCenterPwd888881772688";

	public static bool RunWhileOfficialServiceStopped(Func<bool> action, out string error)
	{
		error = string.Empty;
		if (action == null)
		{
			error = "未提供键盘控制切换操作";
			return false;
		}
		try
		{
			using (new MqttIdentityLease())
			{
				int tickCount = Environment.TickCount;
				while ((uint)(Environment.TickCount - tickCount) < 15000u)
				{
					if (action())
					{
						return true;
					}
					Thread.Sleep(50);
				}
				error = "官方键盘接口在 15 秒内没有释放";
				return false;
			}
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return false;
		}
	}

	public static bool RefreshOfficialKeyboardDiscovery(out string error)
	{
		error = string.Empty;
		try
		{
			using (new MqttIdentityLease())
			{
				Thread.Sleep(150);
			}
			return true;
		}
		catch (Exception ex)
		{
			error = ex.Message;
			return false;
		}
	}

	private static byte[] Utf8Field(string value)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(value ?? string.Empty);
		byte[] array = new byte[bytes.Length + 2];
		array[0] = (byte)(bytes.Length >> 8);
		array[1] = (byte)bytes.Length;
		Buffer.BlockCopy(bytes, 0, array, 2, bytes.Length);
		return array;
	}

	private static void WriteRemainingLength(Stream stream, int length)
	{
		do
		{
			int num = length % 128;
			length /= 128;
			if (length > 0)
			{
				num |= 0x80;
			}
			stream.WriteByte((byte)num);
		}
		while (length > 0);
	}

	private static byte[] ReadExact(Stream stream, int length)
	{
		byte[] array = new byte[length];
		int num;
		for (int i = 0; i < length; i += num)
		{
			num = stream.Read(array, i, length - i);
			if (num == 0)
			{
				throw new EndOfStreamException();
			}
		}
		return array;
	}
}
