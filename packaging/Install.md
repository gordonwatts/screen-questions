## Installing the Windows x64 test build

Download the MSIX and ScreenQuestions.cer from the same GitHub release. Check the certificate thumbprint with the publisher before trusting it. Open the certificate, select **Install Certificate**, choose **Local Machine**, and place it in **Trusted People**. Windows may request administrator approval. Double-click the MSIX and choose **Install**. Later releases signed with the same certificate reuse that trust.

Start **Screen Questions** from Start. Open a Zoom desktop meeting and press **Ctrl+Alt+Q**. Enter a note and press **Ctrl+Enter**. Choose **Export Markdown** to save the session. View the exported file in a Markdown reader that allows image data URIs. Closing the log hides it. Choose **Quit** from its notification-area menu to discard the session.
