namespace mRemoteUG.UI.Forms.OptionsPages
{
    sealed partial class SecurityPage
    {
        /// <summary> 
        /// Required designer variable.
        /// </summary>
        private System.ComponentModel.IContainer components = null;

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

        #region Component Designer generated code

        /// <summary> 
        /// Required method for Designer support - do not modify 
        /// the contents of this method with the code editor.
        /// </summary>
        private void InitializeComponent()
        {
            this.groupConnectionsFile = new System.Windows.Forms.GroupBox();
            this.labelFormat = new System.Windows.Forms.Label();
            this.comboFormat = new System.Windows.Forms.ComboBox();
            this.labelUpgradePolicy = new System.Windows.Forms.Label();
            this.comboUpgradePolicy = new System.Windows.Forms.ComboBox();
            this.labelKdfIterations30 = new System.Windows.Forms.Label();
            this.numberBoxKdfIterations30 = new System.Windows.Forms.NumericUpDown();
            this.chkPerValue30 = new System.Windows.Forms.CheckBox();
            this.labelPerValueWarning = new System.Windows.Forms.Label();
            this.labelObfuscatedWarning = new System.Windows.Forms.Label();
            this.buttonKeySlots = new System.Windows.Forms.Button();
            this.chkEncryptCompleteFile = new System.Windows.Forms.CheckBox();
            this.groupAdvancedSecurityOptions = new System.Windows.Forms.GroupBox();
            this.numberBoxKdfIterations = new System.Windows.Forms.NumericUpDown();
            this.labelKdfIterations = new System.Windows.Forms.Label();
            this.groupConnectionsFile.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numberBoxKdfIterations30)).BeginInit();
            this.groupAdvancedSecurityOptions.SuspendLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numberBoxKdfIterations)).BeginInit();
            this.SuspendLayout();
            //
            // groupConnectionsFile
            //
            this.groupConnectionsFile.Controls.Add(this.labelFormat);
            this.groupConnectionsFile.Controls.Add(this.comboFormat);
            this.groupConnectionsFile.Controls.Add(this.labelUpgradePolicy);
            this.groupConnectionsFile.Controls.Add(this.comboUpgradePolicy);
            this.groupConnectionsFile.Controls.Add(this.labelKdfIterations30);
            this.groupConnectionsFile.Controls.Add(this.numberBoxKdfIterations30);
            this.groupConnectionsFile.Controls.Add(this.chkPerValue30);
            this.groupConnectionsFile.Controls.Add(this.labelPerValueWarning);
            this.groupConnectionsFile.Controls.Add(this.labelObfuscatedWarning);
            this.groupConnectionsFile.Controls.Add(this.buttonKeySlots);
            this.groupConnectionsFile.Location = new System.Drawing.Point(3, 3);
            this.groupConnectionsFile.Name = "groupConnectionsFile";
            this.groupConnectionsFile.Size = new System.Drawing.Size(604, 292);
            this.groupConnectionsFile.TabIndex = 0;
            this.groupConnectionsFile.TabStop = false;
            this.groupConnectionsFile.Text = "Connections file";
            //
            // labelFormat
            //
            this.labelFormat.AutoSize = true;
            this.labelFormat.Location = new System.Drawing.Point(9, 25);
            this.labelFormat.Name = "labelFormat";
            this.labelFormat.Size = new System.Drawing.Size(106, 13);
            this.labelFormat.TabIndex = 0;
            this.labelFormat.Text = "Format of new files:";
            //
            // comboFormat
            //
            this.comboFormat.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.comboFormat.Location = new System.Drawing.Point(260, 22);
            this.comboFormat.Name = "comboFormat";
            this.comboFormat.Size = new System.Drawing.Size(250, 21);
            this.comboFormat.TabIndex = 1;
            //
            // labelUpgradePolicy
            //
            this.labelUpgradePolicy.AutoSize = true;
            this.labelUpgradePolicy.Location = new System.Drawing.Point(9, 52);
            this.labelUpgradePolicy.Name = "labelUpgradePolicy";
            this.labelUpgradePolicy.Size = new System.Drawing.Size(160, 13);
            this.labelUpgradePolicy.TabIndex = 2;
            this.labelUpgradePolicy.Text = "Upgrade 2.9 files when opened:";
            //
            // comboUpgradePolicy
            //
            this.comboUpgradePolicy.DropDownStyle = System.Windows.Forms.ComboBoxStyle.DropDownList;
            this.comboUpgradePolicy.Location = new System.Drawing.Point(260, 49);
            this.comboUpgradePolicy.Name = "comboUpgradePolicy";
            this.comboUpgradePolicy.Size = new System.Drawing.Size(250, 21);
            this.comboUpgradePolicy.TabIndex = 3;
            //
            // labelKdfIterations30
            //
            this.labelKdfIterations30.AutoSize = true;
            this.labelKdfIterations30.Location = new System.Drawing.Point(9, 79);
            this.labelKdfIterations30.Name = "labelKdfIterations30";
            this.labelKdfIterations30.Size = new System.Drawing.Size(160, 13);
            this.labelKdfIterations30.TabIndex = 4;
            this.labelKdfIterations30.Text = "Key derivation iterations (3.0):";
            //
            // numberBoxKdfIterations30
            //
            this.numberBoxKdfIterations30.Increment = new decimal(new int[] {
            10000,
            0,
            0,
            0});
            this.numberBoxKdfIterations30.Location = new System.Drawing.Point(260, 77);
            this.numberBoxKdfIterations30.Maximum = new decimal(new int[] {
            2000000,
            0,
            0,
            0});
            this.numberBoxKdfIterations30.Minimum = new decimal(new int[] {
            100000,
            0,
            0,
            0});
            this.numberBoxKdfIterations30.Name = "numberBoxKdfIterations30";
            this.numberBoxKdfIterations30.Size = new System.Drawing.Size(90, 20);
            this.numberBoxKdfIterations30.TabIndex = 5;
            this.numberBoxKdfIterations30.ThousandsSeparator = true;
            this.numberBoxKdfIterations30.Value = new decimal(new int[] {
            210000,
            0,
            0,
            0});
            //
            // chkPerValue30
            //
            this.chkPerValue30.AutoSize = true;
            this.chkPerValue30.Location = new System.Drawing.Point(12, 106);
            this.chkPerValue30.Name = "chkPerValue30";
            this.chkPerValue30.Size = new System.Drawing.Size(270, 17);
            this.chkPerValue30.TabIndex = 6;
            this.chkPerValue30.Text = "Encrypt only the passwords, not the whole file (3.0)";
            this.chkPerValue30.UseVisualStyleBackColor = true;
            //
            // labelPerValueWarning
            //
            this.labelPerValueWarning.Location = new System.Drawing.Point(28, 128);
            this.labelPerValueWarning.Name = "labelPerValueWarning";
            this.labelPerValueWarning.Size = new System.Drawing.Size(566, 42);
            this.labelPerValueWarning.TabIndex = 7;
            this.labelPerValueWarning.Text = "Only the passwords are encrypted.";
            //
            // labelObfuscatedWarning
            //
            this.labelObfuscatedWarning.Location = new System.Drawing.Point(9, 180);
            this.labelObfuscatedWarning.Name = "labelObfuscatedWarning";
            this.labelObfuscatedWarning.Size = new System.Drawing.Size(585, 70);
            this.labelObfuscatedWarning.TabIndex = 8;
            this.labelObfuscatedWarning.Text = "The connections file has no password, so it is only obfuscated.";
            //
            // buttonKeySlots
            //
            this.buttonKeySlots.AutoSize = true;
            this.buttonKeySlots.Location = new System.Drawing.Point(12, 256);
            this.buttonKeySlots.Name = "buttonKeySlots";
            this.buttonKeySlots.Size = new System.Drawing.Size(120, 23);
            this.buttonKeySlots.TabIndex = 9;
            this.buttonKeySlots.Text = "Key slots...";
            this.buttonKeySlots.UseVisualStyleBackColor = true;
            this.buttonKeySlots.Click += new System.EventHandler(this.buttonKeySlots_Click);
            // 
            // chkEncryptCompleteFile
            // 
            this.chkEncryptCompleteFile.AutoSize = true;
            this.chkEncryptCompleteFile.Location = new System.Drawing.Point(12, 22);
            this.chkEncryptCompleteFile.Name = "chkEncryptCompleteFile";
            this.chkEncryptCompleteFile.Size = new System.Drawing.Size(180, 17);
            this.chkEncryptCompleteFile.TabIndex = 0;
            this.chkEncryptCompleteFile.Text = "Encrypt complete connection file";
            this.chkEncryptCompleteFile.UseVisualStyleBackColor = true;
            //
            // groupAdvancedSecurityOptions
            //
            this.groupAdvancedSecurityOptions.Controls.Add(this.chkEncryptCompleteFile);
            this.groupAdvancedSecurityOptions.Controls.Add(this.numberBoxKdfIterations);
            this.groupAdvancedSecurityOptions.Controls.Add(this.labelKdfIterations);
            this.groupAdvancedSecurityOptions.Location = new System.Drawing.Point(3, 301);
            this.groupAdvancedSecurityOptions.Name = "groupAdvancedSecurityOptions";
            this.groupAdvancedSecurityOptions.Size = new System.Drawing.Size(604, 80);
            this.groupAdvancedSecurityOptions.TabIndex = 1;
            this.groupAdvancedSecurityOptions.TabStop = false;
            this.groupAdvancedSecurityOptions.Text = "Format 2.9 files";
            //
            // numberBoxKdfIterations
            //
            this.numberBoxKdfIterations.Increment = new decimal(new int[] {
            1000,
            0,
            0,
            0});
            this.numberBoxKdfIterations.Location = new System.Drawing.Point(260, 47);
            this.numberBoxKdfIterations.Maximum = new decimal(new int[] {
            50000,
            0,
            0,
            0});
            this.numberBoxKdfIterations.Minimum = new decimal(new int[] {
            1000,
            0,
            0,
            0});
            this.numberBoxKdfIterations.Name = "numberBoxKdfIterations";
            this.numberBoxKdfIterations.Size = new System.Drawing.Size(90, 20);
            this.numberBoxKdfIterations.TabIndex = 5;
            this.numberBoxKdfIterations.ThousandsSeparator = true;
            this.numberBoxKdfIterations.Value = new decimal(new int[] {
            1000,
            0,
            0,
            0});
            //
            // labelKdfIterations
            //
            this.labelKdfIterations.AutoSize = true;
            this.labelKdfIterations.Location = new System.Drawing.Point(9, 50);
            this.labelKdfIterations.Name = "labelKdfIterations";
            this.labelKdfIterations.Size = new System.Drawing.Size(166, 13);
            this.labelKdfIterations.TabIndex = 4;
            this.labelKdfIterations.Text = "Key Derivation Function Iterations";
            // 
            // SecurityPage
            // 
            this.AutoScaleDimensions = new System.Drawing.SizeF(6F, 13F);
            this.AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;
            this.Controls.Add(this.groupConnectionsFile);
            this.Controls.Add(this.groupAdvancedSecurityOptions);
            this.Name = "SecurityPage";
            this.Size = new System.Drawing.Size(610, 489);
            this.groupConnectionsFile.ResumeLayout(false);
            this.groupConnectionsFile.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numberBoxKdfIterations30)).EndInit();
            this.groupAdvancedSecurityOptions.ResumeLayout(false);
            this.groupAdvancedSecurityOptions.PerformLayout();
            ((System.ComponentModel.ISupportInitialize)(this.numberBoxKdfIterations)).EndInit();
            this.ResumeLayout(false);
            this.PerformLayout();

        }

        #endregion

        private System.Windows.Forms.GroupBox groupConnectionsFile;
        private System.Windows.Forms.Label labelFormat;
        private System.Windows.Forms.ComboBox comboFormat;
        private System.Windows.Forms.Label labelUpgradePolicy;
        private System.Windows.Forms.ComboBox comboUpgradePolicy;
        private System.Windows.Forms.Label labelKdfIterations30;
        private System.Windows.Forms.NumericUpDown numberBoxKdfIterations30;
        private System.Windows.Forms.CheckBox chkPerValue30;
        private System.Windows.Forms.Label labelPerValueWarning;
        private System.Windows.Forms.Label labelObfuscatedWarning;
        private System.Windows.Forms.Button buttonKeySlots;
        internal System.Windows.Forms.CheckBox chkEncryptCompleteFile;
        private System.Windows.Forms.GroupBox groupAdvancedSecurityOptions;
        private System.Windows.Forms.NumericUpDown numberBoxKdfIterations;
        private System.Windows.Forms.Label labelKdfIterations;
    }
}
