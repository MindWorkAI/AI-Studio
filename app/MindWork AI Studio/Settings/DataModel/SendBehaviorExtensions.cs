using Microsoft.AspNetCore.Components.Web;

namespace AIStudio.Settings.DataModel;

public static class SendBehaviorExtensions
{
    /// <summary>
    /// The attribute which names the send shortcut on a message field, for the script in app.js.
    /// </summary>
    public const string SEND_SHORTCUT_ATTRIBUTE = "data-send-shortcut";

    /// <param name="behavior">The shortcut the person chose for sending.</param>
    extension(SendBehavior behavior)
    {
        /// <summary>
        /// Checks whether a key pressed in a message field sends the message.
        /// </summary>
        /// <remarks>
        /// Every message field of the app reads the keys this way, so that the shortcut chosen for the chat holds
        /// wherever the person writes to a model.<br/><br/>
        ///
        /// A message field reads the key as it goes down: that is when the field would get its line break,
        /// which the script in app.js keeps out whenever the key sends, see SendShortcutName. Reading the
        /// key as it comes up instead sent the message with that line break in it, and a modifier let go
        /// before the key turned a line break into sending. A key held down sends once, and Enter which
        /// confirms the text of an input method, such as one for Japanese, sends nothing.
        /// </remarks>
        /// <param name="keyEvent">The key pressed.</param>
        /// <returns>True when the key sends the message.</returns>
        public bool IsSendShortcut(KeyboardEventArgs keyEvent)
        {
            if (keyEvent.Repeat || keyEvent.Key is "Process")
                return false;

            // Either enter or numpad enter:
            var key = keyEvent.Code.ToLowerInvariant();
            if (key is not ("enter" or "numpadenter"))
                return false;

            var isModifier = keyEvent.AltKey || keyEvent.CtrlKey || keyEvent.MetaKey || keyEvent.ShiftKey;
            return behavior switch
            {
                SendBehavior.ENTER_IS_SENDING => !isModifier,
                SendBehavior.MODIFER_ENTER_IS_SENDING => isModifier,

                _ => false
            };
        }

        /// <summary>
        /// The name of the shortcut for the script in app.js, which keeps the line break of a sending key out of the field.
        /// </summary>
        /// <remarks>
        /// The script decides with the same keys as IsSendShortcut, since the key which sends must not
        /// add a line break, and every other one must.
        /// </remarks>
        public string SendShortcutName => behavior switch
        {
            SendBehavior.ENTER_IS_SENDING => "enter",
            SendBehavior.MODIFER_ENTER_IS_SENDING => "modifier-enter",

            _ => "none"
        };
    }
}