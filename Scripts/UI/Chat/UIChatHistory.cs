using System.Collections.Generic;

namespace MultiplayerARPG
{
    public static class UIChatHistory
    {
        public const int MAX_CHAT_HISTORY = 50;
        public static readonly List<ChatMessage> ChatMessages = new List<ChatMessage>();

        /// <summary>
        /// Starts recording the client's chat messages. A network manager calls this each time a client starts: stopping
        /// a client or server cleans every handler off the client's chat event (<see cref="ClientGenericActions.Clean"/>),
        /// so a handler added once would stop recording after the first disconnect. Calling it again adds no second handler.
        /// </summary>
        public static void Subscribe()
        {
            ClientGenericActions.onClientReceiveChatMessage -= OnReceiveChat;
            ClientGenericActions.onClientReceiveChatMessage += OnReceiveChat;
        }

        private static void OnReceiveChat(ChatMessage chatMessage)
        {
            ChatMessages.Add(chatMessage);
            if (ChatMessages.Count > MAX_CHAT_HISTORY)
                ChatMessages.RemoveAt(0);
        }
    }
}
