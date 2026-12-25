namespace ASMPTool
{
    partial class frmMttSelection
    {
        /// <summary>
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;
        private System.Windows.Forms.Button btnUncheckAll;

        /// <summary>
        /// Clean up any resources being used.
        /// </summary>
        /// <param name="disposing">true if managed resources should be disposed; otherwise, false.</param>
        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null))
            {
                components.Dispose();
            }
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        /// <summary>
        /// Required method for Designer support - do not modify
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(frmMttSelection));
            btnUncheckAll = new Button();
            btnConfirm = new Button();
            checkedListBoxItems = new CheckedListBox();
            btnCancel = new Button();
            chkLoopTest = new CheckBox();
            numLoopCount = new NumericUpDown();
            lbLoopCount = new Label();
            lbLoopDelay = new Label();
            numLoopDelaySeconds = new NumericUpDown();
            lbLoopDelayUnit = new Label();
            label1 = new Label();
            checkedListBoxSubItems = new CheckedListBox();
            label2 = new Label();
            picSave = new PictureBox();
            saveFileDialog = new SaveFileDialog();
            btnExportCsv = new Button();
            btnImportCsv = new Button();
            chkDocSimMode = new CheckBox();
            grpTestOptions = new GroupBox();
            ((System.ComponentModel.ISupportInitialize)numLoopCount).BeginInit();
            ((System.ComponentModel.ISupportInitialize)numLoopDelaySeconds).BeginInit();
            ((System.ComponentModel.ISupportInitialize)picSave).BeginInit();
            grpTestOptions.SuspendLayout();
            SuspendLayout();
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.Font = new Font("Microsoft JhengHei UI", 15F);
            label1.Location = new Point(12, 9);
            label1.Name = "label1";
            label1.Size = new Size(122, 32);
            label1.TabIndex = 5;
            label1.Text = "任務 Task";
            // 
            // btnUncheckAll
            // 
            btnUncheckAll.Location = new Point(160, 7);
            btnUncheckAll.Name = "btnUncheckAll";
            btnUncheckAll.Size = new Size(120, 32);
            btnUncheckAll.TabIndex = 9;
            btnUncheckAll.Text = "全部取消";
            btnUncheckAll.UseVisualStyleBackColor = true;
            btnUncheckAll.Click += btnUncheckAll_Click;
            // 
            // label2
            // 
            label2.AutoSize = true;
            label2.Font = new Font("Microsoft JhengHei UI", 15F);
            label2.Location = new Point(428, 9);
            label2.Name = "label2";
            label2.Size = new Size(123, 32);
            label2.TabIndex = 7;
            label2.Text = "項目 Item";
            // 
            // picSave
            // 
            picSave.Image = (Image)resources.GetObject("picSave.Image");
            picSave.Location = new Point(790, 4);
            picSave.Name = "picSave";
            picSave.Size = new Size(43, 40);
            picSave.SizeMode = PictureBoxSizeMode.StretchImage;
            picSave.TabIndex = 8;
            picSave.TabStop = false;
            picSave.Click += picSave_Click;
            // 
            // checkedListBoxItems
            // 
            checkedListBoxItems.Font = new Font("Microsoft JhengHei UI", 11F);
            checkedListBoxItems.FormattingEnabled = true;
            checkedListBoxItems.Location = new Point(12, 49);
            checkedListBoxItems.Name = "checkedListBoxItems";
            checkedListBoxItems.Size = new Size(405, 394);
            checkedListBoxItems.TabIndex = 1;
            checkedListBoxItems.ItemCheck += checkedListBoxItems_ItemCheck;
            checkedListBoxItems.SelectedIndexChanged += checkedListBoxItems_SelectedIndexChanged;
            // 
            // checkedListBoxSubItems
            // 
            checkedListBoxSubItems.Font = new Font("Microsoft JhengHei UI", 11F);
            checkedListBoxSubItems.FormattingEnabled = true;
            checkedListBoxSubItems.Location = new Point(428, 49);
            checkedListBoxSubItems.Name = "checkedListBoxSubItems";
            checkedListBoxSubItems.Size = new Size(405, 394);
            checkedListBoxSubItems.TabIndex = 6;
            checkedListBoxSubItems.ItemCheck += checkedListBoxSubItems_ItemCheck;
            // 
            // btnExportCsv
            // 
            btnExportCsv.Location = new Point(12, 452);
            btnExportCsv.Name = "btnExportCsv";
            btnExportCsv.Size = new Size(105, 32);
            btnExportCsv.TabIndex = 10;
            btnExportCsv.Text = "INI > CSV";
            btnExportCsv.UseVisualStyleBackColor = true;
            btnExportCsv.Click += btnExportCsv_Click;
            // 
            // btnImportCsv
            // 
            btnImportCsv.Location = new Point(125, 452);
            btnImportCsv.Name = "btnImportCsv";
            btnImportCsv.Size = new Size(105, 32);
            btnImportCsv.TabIndex = 11;
            btnImportCsv.Text = "CSV > INI";
            btnImportCsv.UseVisualStyleBackColor = true;
            btnImportCsv.Click += btnImportCsv_Click;
            // 
            // grpTestOptions
            // 
            grpTestOptions.Controls.Add(chkLoopTest);
            grpTestOptions.Controls.Add(lbLoopCount);
            grpTestOptions.Controls.Add(numLoopCount);
            grpTestOptions.Controls.Add(lbLoopDelay);
            grpTestOptions.Controls.Add(numLoopDelaySeconds);
            grpTestOptions.Controls.Add(lbLoopDelayUnit);
            grpTestOptions.Controls.Add(chkDocSimMode);
            grpTestOptions.Font = new Font("Microsoft JhengHei UI", 10F);
            grpTestOptions.Location = new Point(12, 492);
            grpTestOptions.Name = "grpTestOptions";
            grpTestOptions.Size = new Size(821, 102);
            grpTestOptions.TabIndex = 12;
            grpTestOptions.TabStop = false;
            grpTestOptions.Text = "測試選項 Options";
            // 
            // chkLoopTest
            // 
            chkLoopTest.AutoSize = true;
            chkLoopTest.Font = new Font("Microsoft JhengHei UI", 11F);
            chkLoopTest.Location = new Point(14, 26);
            chkLoopTest.Name = "chkLoopTest";
            chkLoopTest.Size = new Size(188, 28);
            chkLoopTest.TabIndex = 0;
            chkLoopTest.Text = "循環測試 LoopTest";
            chkLoopTest.UseVisualStyleBackColor = true;
            chkLoopTest.CheckedChanged += chkLoopTest_CheckedChanged;
            // 
            // lbLoopCount
            // 
            lbLoopCount.AutoSize = true;
            lbLoopCount.Font = new Font("Microsoft JhengHei UI", 11F);
            lbLoopCount.Location = new Point(240, 28);
            lbLoopCount.Name = "lbLoopCount";
            lbLoopCount.Size = new Size(58, 24);
            lbLoopCount.TabIndex = 1;
            lbLoopCount.Text = "次數：";
            // 
            // numLoopCount
            // 
            numLoopCount.Enabled = false;
            numLoopCount.Font = new Font("Microsoft JhengHei UI", 11F);
            numLoopCount.Location = new Point(305, 24);
            numLoopCount.Maximum = 99999;
            numLoopCount.Minimum = 1;
            numLoopCount.Name = "numLoopCount";
            numLoopCount.Size = new Size(100, 31);
            numLoopCount.TabIndex = 2;
            numLoopCount.TextAlign = HorizontalAlignment.Center;
            numLoopCount.Value = 1;
            // 
            // lbLoopDelay
            // 
            lbLoopDelay.AutoSize = true;
            lbLoopDelay.Font = new Font("Microsoft JhengHei UI", 11F);
            lbLoopDelay.Location = new Point(428, 28);
            lbLoopDelay.Name = "lbLoopDelay";
            lbLoopDelay.Size = new Size(96, 24);
            lbLoopDelay.TabIndex = 3;
            lbLoopDelay.Text = "間隔延遲：";
            // 
            // numLoopDelaySeconds
            // 
            numLoopDelaySeconds.Enabled = false;
            numLoopDelaySeconds.Font = new Font("Microsoft JhengHei UI", 11F);
            numLoopDelaySeconds.Location = new Point(534, 24);
            numLoopDelaySeconds.Maximum = 3600;
            numLoopDelaySeconds.Minimum = 0;
            numLoopDelaySeconds.Name = "numLoopDelaySeconds";
            numLoopDelaySeconds.Size = new Size(95, 31);
            numLoopDelaySeconds.TabIndex = 4;
            numLoopDelaySeconds.TextAlign = HorizontalAlignment.Center;
            numLoopDelaySeconds.Value = 0;
            // 
            // lbLoopDelayUnit
            // 
            lbLoopDelayUnit.AutoSize = true;
            lbLoopDelayUnit.Font = new Font("Microsoft JhengHei UI", 11F);
            lbLoopDelayUnit.Location = new Point(636, 28);
            lbLoopDelayUnit.Name = "lbLoopDelayUnit";
            lbLoopDelayUnit.Size = new Size(30, 24);
            lbLoopDelayUnit.TabIndex = 5;
            lbLoopDelayUnit.Text = "秒";
            // 
            // chkDocSimMode
            // 
            chkDocSimMode.AutoSize = true;
            chkDocSimMode.Font = new Font("Microsoft JhengHei UI", 11F);
            chkDocSimMode.Location = new Point(14, 63);
            chkDocSimMode.Name = "chkDocSimMode";
            chkDocSimMode.Size = new Size(510, 28);
            chkDocSimMode.TabIndex = 6;
            chkDocSimMode.Text = "文件模擬模式 (僅執行 Msg/Scan/USB 視窗，其餘不載入 DLL 等 F1，單次)";
            chkDocSimMode.UseVisualStyleBackColor = true;
            chkDocSimMode.CheckedChanged += chkDocSimMode_CheckedChanged;
            // 
            // btnConfirm
            // 
            btnConfirm.Font = new Font("Microsoft JhengHei UI", 11.5F);
            btnConfirm.Location = new Point(477, 606);
            btnConfirm.Name = "btnConfirm";
            btnConfirm.Size = new Size(172, 42);
            btnConfirm.TabIndex = 0;
            btnConfirm.Text = "確定 Confirm";
            btnConfirm.UseVisualStyleBackColor = true;
            btnConfirm.Click += btnConfirm_Click;
            // 
            // btnCancel
            // 
            btnCancel.Font = new Font("Microsoft JhengHei UI", 11.5F);
            btnCancel.Location = new Point(661, 606);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new Size(172, 42);
            btnCancel.TabIndex = 2;
            btnCancel.Text = "取消 Cancel";
            btnCancel.UseVisualStyleBackColor = true;
            btnCancel.Click += btnCancel_Click;
            // 
            // frmMttSelection
            // 
            AutoScaleDimensions = new SizeF(9F, 19F);
            AutoScaleMode = AutoScaleMode.Font;
            BackColor = SystemColors.HighlightText;
            ClientSize = new Size(845, 660);
            Controls.Add(grpTestOptions);
            Controls.Add(btnImportCsv);
            Controls.Add(btnExportCsv);
            Controls.Add(picSave);
            Controls.Add(label2);
            Controls.Add(checkedListBoxSubItems);
            Controls.Add(label1);
            Controls.Add(btnCancel);
            Controls.Add(checkedListBoxItems);
            Controls.Add(btnConfirm);
            Controls.Add(btnUncheckAll);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "frmMttSelection";
            StartPosition = FormStartPosition.CenterParent;
            Text = "MTT 工程設定 (MTT Settings)";
            ((System.ComponentModel.ISupportInitialize)numLoopCount).EndInit();
            ((System.ComponentModel.ISupportInitialize)numLoopDelaySeconds).EndInit();
            ((System.ComponentModel.ISupportInitialize)picSave).EndInit();
            grpTestOptions.ResumeLayout(false);
            grpTestOptions.PerformLayout();
            ResumeLayout(false);
            PerformLayout();
        }

        #endregion

        private Button btnConfirm;
        private CheckedListBox checkedListBoxItems;
        private Button btnCancel;
        private CheckBox chkLoopTest;
        private NumericUpDown numLoopCount;
        private Label lbLoopCount;
        private Label lbLoopDelay;
        private NumericUpDown numLoopDelaySeconds;
        private Label lbLoopDelayUnit;
        private Label label1;
        private CheckedListBox checkedListBoxSubItems;
        private Label label2;
        private PictureBox picSave;
        private SaveFileDialog saveFileDialog;
        private Button btnExportCsv;
        private Button btnImportCsv;
        private CheckBox chkDocSimMode;
        private GroupBox grpTestOptions;
    }
}
