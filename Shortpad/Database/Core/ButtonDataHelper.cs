using Shortpad.Contracts.Models;
using System.Data.SQLite;
using Shortpad.Models;

namespace Shortpad.Database.Core
{
    public static class ButtonDataHelper
    {
        private static string ReadActionUid(SQLiteDataReader reader)
        {
            try
            {
                int index = reader.GetOrdinal("ActionUid");
                return reader.IsDBNull(index) ? string.Empty : reader.GetString(index);
            }
            catch (IndexOutOfRangeException) { return string.Empty; }
        }

        /// <summary>
        /// 从 SQLiteDataReader 中读取数据并构造 ButtonData 对象
        /// </summary>
        public static ButtonData FromReader(SQLiteDataReader reader)
        {
            ActionType? parsedActionType = null;
            if (!reader.IsDBNull(10))
            {
                var rawActionType = reader.GetString(10);
                if (!string.IsNullOrWhiteSpace(rawActionType) &&
                    Enum.TryParse<ActionType>(rawActionType, ignoreCase: true, out var enumValue))
                {
                    parsedActionType = enumValue;
                }
            }

            return new ButtonData
            {
                ActionUid = ReadActionUid(reader),
                ButtonID = reader.IsDBNull(0) ? 0 : reader.GetInt32(0),
                Title = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                Location = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                ImagePath = reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                Data1 = reader.IsDBNull(4) ? null : reader.GetString(4),
                Data2 = reader.IsDBNull(5) ? null : reader.GetString(5),
                Data3 = reader.IsDBNull(6) ? null : reader.GetString(6),
                Description = reader.IsDBNull(7) ? string.Empty : reader.GetString(7),
                CreateTime = reader.IsDBNull(8) ? default : reader.GetDateTime(8),
                LatestEditTime = reader.IsDBNull(9) ? default : reader.GetDateTime(9),
                ActionType = parsedActionType,
                UsedTimes = reader.IsDBNull(11) ? 0 : reader.GetInt32(11)
            };
        }
    }
}