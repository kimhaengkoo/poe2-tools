using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PoE2BuildGuide
{
    // [PoB 가져오기] 창: 코드/링크 + 빌드 이름 → builds\이름.json 저장
    internal class ImportForm : Form
    {
        private static readonly Color BgColor = Color.FromArgb(22, 22, 26);
        private static readonly Color TextColor = Color.FromArgb(222, 222, 222);
        private static readonly Color DimColor = Color.FromArgb(135, 135, 145);

        private TextBox txtCode, txtName;
        private Label lblStatus;
        private Button btnOk, btnCancel;
        private bool busy;

        public string SavedPath;     // 저장된 json 경로 (성공 시)

        public ImportForm()
        {
            Text = "PoB 가져오기";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = BgColor;
            ForeColor = TextColor;
            Font = new Font("Malgun Gothic", 9.5f);
            ClientSize = new Size(560, 410);

            // 가져오는 곳 안내 (예시 링크를 누르면 입력칸에 들어감)
            Label h0 = MakeLabel("가져오는 곳: 아래 두 사이트의 PoB 링크 또는 PoB 코드를 복사해서 붙여넣으세요", 14, 10);
            h0.ForeColor = Color.FromArgb(240, 200, 110);
            LinkLabel h1 = ExampleLink("① pobb.in 링크      예) ", "https://pobb.in/w70aFlSM_WgV", 34);
            LinkLabel h2 = ExampleLink("② poe.ninja 링크   예) ", "https://poe.ninja/poe2/pob/23dfe", 58);
            Label h3 = MakeLabel("· 가이드의 'Path of Building Code' 복사 버튼으로 코드 자체를 붙여넣어도 됩니다", 14, 82);
            h3.ForeColor = DimColor;
            Label h4 = MakeLabel("· 예시 링크를 누르면 입력칸에 들어갑니다 (돌개바람 잼링 PoB).  maxroll 플래너 링크는 안 됩니다", 14, 102);
            h4.ForeColor = DimColor;

            Label l1 = MakeLabel("PoB 코드 또는 링크", 14, 130);
            txtCode = new TextBox();
            txtCode.Multiline = true;
            txtCode.ScrollBars = ScrollBars.Vertical;
            txtCode.WordWrap = true;
            txtCode.Location = new Point(14, 154);
            txtCode.Size = new Size(532, 104);
            Dark(txtCode);

            Label l2 = MakeLabel("빌드 이름 (콤보박스에 보일 이름, 비우면 자동)", 14, 268);
            txtName = new TextBox();
            txtName.Location = new Point(14, 292);
            txtName.Size = new Size(532, 26);
            Dark(txtName);

            lblStatus = MakeLabel("", 14, 326);
            lblStatus.Size = new Size(532, 40);
            lblStatus.AutoSize = false;
            lblStatus.ForeColor = DimColor;

            btnOk = MakeButton("가져오기", 350);
            btnOk.BackColor = Color.FromArgb(60, 90, 140);
            btnOk.Click += delegate { RunImport(); };
            btnCancel = MakeButton("취소", 456);
            btnCancel.Click += delegate { if (!busy) { DialogResult = DialogResult.Cancel; Close(); } };

            Controls.AddRange(new Control[] { h0, h1, h2, h3, h4, l1, txtCode, l2, txtName, lblStatus, btnOk, btnCancel });
            AcceptButton = null; // 코드 칸에서 Enter는 줄바꿈 아님(멀티라인) → 버튼으로만 실행
            CancelButton = btnCancel;

            // 클립보드에 코드/링크가 있으면 미리 넣어 줌
            try
            {
                string clip = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : "";
                if (clip.Length > 0 && clip.Length < 200000 &&
                    (clip.StartsWith("http") || (clip.Length > 100 && clip.IndexOf(' ') < 0)))
                    txtCode.Text = clip;
            }
            catch { }
        }

        private Label MakeLabel(string text, int x, int y)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(x, y);
            l.ForeColor = TextColor;
            return l;
        }

        // "설명 + 예시 링크" 한 줄. 링크 부분을 누르면 입력칸에 넣음
        private LinkLabel ExampleLink(string prefix, string url, int y)
        {
            LinkLabel l = new LinkLabel();
            l.AutoSize = true;
            l.Location = new Point(14, y);
            l.Text = prefix + url;
            l.LinkArea = new LinkArea(prefix.Length, url.Length);
            l.ForeColor = TextColor;
            l.LinkColor = Color.FromArgb(130, 180, 255);
            l.ActiveLinkColor = Color.FromArgb(240, 200, 110);
            l.VisitedLinkColor = Color.FromArgb(130, 180, 255);
            l.LinkClicked += delegate
            {
                txtCode.Text = url;
                txtCode.Focus();
                txtCode.SelectionStart = txtCode.TextLength;
            };
            return l;
        }

        private Button MakeButton(string text, int x)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 70, 82);
            b.BackColor = Color.FromArgb(46, 46, 54);
            b.ForeColor = TextColor;
            b.Location = new Point(x, 368);
            b.Size = new Size(90, 30);
            return b;
        }

        private static void Dark(TextBox t)
        {
            t.BackColor = Color.FromArgb(44, 44, 52);
            t.ForeColor = TextColor;
            t.BorderStyle = BorderStyle.FixedSingle;
        }

        private void SetStatus(string s)
        {
            if (InvokeRequired) { BeginInvoke(new Action<string>(SetStatus), s); return; }
            lblStatus.ForeColor = DimColor;
            lblStatus.Text = s;
        }

        private async void RunImport()
        {
            if (busy) return;
            string input = txtCode.Text.Trim();
            string name = txtName.Text.Trim();
            busy = true;
            btnOk.Enabled = false;
            try
            {
                BuildGuide b = await Task.Run(() =>
                {
                    string code = PobImporter.ResolveCode(input, SetStatus);
                    SetStatus("PoB 코드 해석 중...");
                    string xml = PobImporter.DecodeXml(code);
                    SetStatus("빌드 정리 중 (젬·장비·패시브 이름 변환)...");
                    return PobImporter.Convert(xml, name, input.StartsWith("http") ? input : null, SetStatus);
                });

                string path = PobImporter.FilePathFor(b);
                if (File.Exists(path))
                {
                    DialogResult r = MessageBox.Show(this, "'" + Path.GetFileName(path) + "' 파일이 이미 있습니다.\n덮어쓸까요?",
                        "PoB 가져오기", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (r != DialogResult.Yes)
                    {
                        SetStatus("취소했습니다. 빌드 이름을 바꿔서 다시 가져오세요.");
                        return;
                    }
                }
                SavedPath = PobImporter.Save(b);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                lblStatus.ForeColor = Color.FromArgb(230, 120, 110);
                lblStatus.Text = ex.Message;
            }
            finally
            {
                busy = false;
                if (!IsDisposed) btnOk.Enabled = true;
            }
        }
    }
}
