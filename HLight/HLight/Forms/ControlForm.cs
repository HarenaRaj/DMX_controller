using HLight.Controls;
using HLight.Enums;
using HLight.Forms;
using HLight.Models;
using HLight.Repositories;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO.Ports;
using System.Linq;
using System.Windows.Forms;

namespace HLight
{
    public partial class ControlForm : MetroFramework.Forms.MetroForm
    {
        private HChannelControl _channelControl;

        //private List<StoreLed> _storeLeds = new List<StoreLed>()
        //{
        //    new StoreLed() {
        //        Id = 1,
        //        Name = "Par Led LPC007H",
        //        NumberChannel = 7,
        //        Type = LedType.LPC007H,
        //        Channels = new List<StoreLedChannel>()
        //        {
        //            new StoreLedChannel() {Id = 1, ChannelNumber = 1, Type = ChannelType.Dimmer},
        //            new StoreLedChannel() {Id = 2, ChannelNumber = 2, Type = ChannelType.Red},
        //            new StoreLedChannel() {Id = 3, ChannelNumber = 3, Type = ChannelType.Green},
        //            new StoreLedChannel() {Id = 4, ChannelNumber = 4, Type = ChannelType.Blue},
        //            new StoreLedChannel() {Id = 5, ChannelNumber = 5, Type = ChannelType.Strobe},
        //            new StoreLedChannel() {Id = 6, ChannelNumber = 6, Type = ChannelType.SetProgram},
        //            new StoreLedChannel() {Id = 7, ChannelNumber = 7, Type = ChannelType.Speed},
        //        }
        //    },
        //    new StoreLed() {
        //        Id = 2,
        //        Name = "Par Led LPC007",
        //        NumberChannel = 7,
        //        Type = LedType.LPC007,
        //        Channels = new List<StoreLedChannel>()
        //        {
        //            new StoreLedChannel() {Id = 1, ChannelNumber = 1, Type = ChannelType.Dimmer},
        //            new StoreLedChannel() {Id = 2, ChannelNumber = 2, Type = ChannelType.Red},
        //            new StoreLedChannel() {Id = 3, ChannelNumber = 3, Type = ChannelType.Green},
        //            new StoreLedChannel() {Id = 4, ChannelNumber = 4, Type = ChannelType.Blue},
        //            new StoreLedChannel() {Id = 5, ChannelNumber = 5, Type = ChannelType.Strobe},
        //            new StoreLedChannel() {Id = 6, ChannelNumber = 6, Type = ChannelType.SetProgram},
        //            new StoreLedChannel() {Id = 7, ChannelNumber = 7, Type = ChannelType.Speed},
        //        }
        //    }
        //};
        private List<StoreLed> _storeLeds;

        private List<Led> _leds;

        private List<Group> _groups;

        private List<HLedControl> _ledControls = new List<HLedControl>();

        private List<HLedControl> _selectedLedControls = new List<HLedControl>();

        private List<HGroupControl> _groupControls = new List<HGroupControl>();

        private bool _ctrlPressed;

        private StoreLedRepository _storeLedRepository;
        private LedRepository _ledRepository;
        private GroupRepository _groupRepository;
        private Universe _universe;
        private bool _ledIsMove = false;
        private SerialPort _serialPort;
        private byte[] _dmxData = new byte[5];
        public ControlForm()
        {
            InitializeComponent();

            string[] ports = SerialPort.GetPortNames();
            foreach (string port in ports)
            {
                ComComboBox.Items.Add(port);
            }
            if (ports.Length > 0)
            {
                ComComboBox.SelectedIndex = 0;
            }

            _dmxData[0] = 0;
            for (int i = 1; i < _dmxData.Length; i++)
            {
                _dmxData[i] = 0;
            }

            this.KeyPreview = true;

            _universe = UniverseRepository.GetInstance().GetUniverseById(1);
            _ledRepository = LedRepository.GetInstance();
            _storeLedRepository = StoreLedRepository.GetInstance();
            _storeLeds = _storeLedRepository.GetStoreLeds();
            _leds = _ledRepository.GetLedsByUniverseId(_universe.Id);
            _groupRepository = GroupRepository.GetInstance();
            _groups = _groupRepository.GetGroups();

            _channelControl = new HChannelControl(_ledControls, _selectedLedControls, _groupControls);
            _channelControl.Visible = false;
            _channelControl.Dock = DockStyle.Bottom;
            UniversePanel.Controls.Add(_channelControl);

            foreach (var led in _storeLeds)
            {
                var lebBox = new HStoreLedControl(led);
                lebBox.Name = led.Name;
                lebBox.Size = new Size(80, 120);
                lebBox.Cursor = Cursors.Hand;
                lebBox.MouseDown += this.ledBox_Click;
                this.LedPanel.Controls.Add(lebBox);
            }

            foreach (var led in _leds)
            {
                insertLedInUniverseControl(led);
            }

            foreach (var group in _groups)
            {
                var groupLeds = _groupRepository.GetLedInGroup(group.Key);
                if (groupLeds.Count > 0)
                {
                    var ledControls = _ledControls.Where(x => groupLeds.Any(g => g.Key == x.Led.Key)).ToList();
                    insertGroupInGroupPanel(ledControls, group);
                }
                else
                {
                    insertGroupInGroupPanel(_selectedLedControls, group);
                }
            }
        }

        private void ledBox_Click(object sender, MouseEventArgs e)
        {
            var ledControl = (HStoreLedControl) sender;
            var existLedControls = this.UniversePanel.Controls.OfType<HLedControl>().Where(x => x.Led.StoreLed.Type == ledControl.Led.Type);
            var newLed = new Led()
            {
                Key = Guid.NewGuid(),
                ChannelBegin = 1,
                Name = $"{ledControl.Led.Name} {existLedControls.Count() + 1}",
                StoreLed = ledControl.Led,
                StoreLedId = ledControl.Led.Id,
                UniverseId = _universe.Id,
                Channels = new List<LedChannel>()
            };

            foreach (var channel in ledControl.Led.Channels)
            {
                var newChannel = new LedChannel()
                {
                    ChannelNumber = channel.ChannelNumber,
                    Value = channel.Type == ChannelType.Dimmer ? 255 : 0,
                    Type = channel.Type
                };
                newLed.Channels.Add(newChannel);
            }

            _ledRepository.InsertLed(newLed);

            insertLedInUniverseControl(newLed);
        }

        private void insertLedInUniverseControl(Led led)
        {
            var controlCount = this.UniversePanel.Controls.Count;

            var newLedControl = new HLedControl(led, _channelControl.ChannelMasterDimmerBar);
            newLedControl.Size = new Size(80, 120);
            newLedControl.Cursor = Cursors.Hand;
            newLedControl.Location = new Point(led.PositionX, led.PositionY);
            newLedControl.MouseDown += NewLedControl_MouseDown;
            newLedControl.MouseUp += NewLedControl_MouseUp;
            newLedControl.Move += NewLedControl_Move;
            ControlExtension.Draggable(newLedControl, true);

            _ledControls.Add(newLedControl);
            this.UniversePanel.Controls.Add(newLedControl);
        }

        private void NewLedControl_MouseUp(object sender, MouseEventArgs e)
        {
            var ledControl = (HLedControl)sender;
            if (_ledIsMove)
            {
                _ledIsMove= false;
                _ledRepository.UpdatePosition(ledControl.Led.Key, ledControl.Location.X, ledControl.Location.Y);
            }
        }

        private void NewLedControl_Move(object sender, EventArgs e)
        {
            _ledIsMove = true;
        }

        private void NewLedControl_MouseDown(object sender, MouseEventArgs e)
        {
            var ledControl = (HLedControl)sender;
            var currentLed = _ledControls.Where(x => x.Led.Key == ledControl.Led.Key).FirstOrDefault();
            if (_ctrlPressed && currentLed.IsSelected)
            {
                currentLed.SetSelected(false);
            }
            else
            {
                currentLed.SetSelected(true);
            }
            
            if (e.Button == MouseButtons.Right)
            {
                LedContextMenu.Show(ledControl, e.X, e.Y);
                if (_selectedLedControls.Count < 2)
                {
                    this.unselectOtherLeds(currentLed);
                }
            }
            else
            {
                if (!_ctrlPressed)
                {
                    this.unselectOtherLeds(currentLed);
                }
                initChannel();

                if (_selectedLedControls.Count > 1)
                {
                    _channelControl.LedInfoPanel.Visible = false;
                }
                else
                {
                    _channelControl.LedInfoPanel.Visible = true;
                }

                _channelControl.Visible = true;
                GroupParentPanel.Show();
            }
        }

        private void initChannel()
        {
            _selectedLedControls = _ledControls.Where(x => x.IsSelected).ToList();
            this.setSelectedGroups(_selectedLedControls);
            if (_channelControl == null || _channelControl.IsDisposed)
            {
                _channelControl = new HChannelControl(_ledControls, _selectedLedControls, _groupControls);
            }
            else
            {
                _channelControl.Init(_ledControls, _selectedLedControls, _groupControls);
            }
        }

        private void unselectOtherLeds(HLedControl currentLed)
        {
            foreach (var ledControl in _ledControls)
            {
                if (ledControl.Led.Key != currentLed.Led.Key)
                {
                    ledControl.SetSelected(false);
                }
            }
        }

        private void selectAllLeds()
        {
            foreach (var ledControl in _ledControls)
            {
                ledControl.SetSelected(true);
            }
            _selectedLedControls = _ledControls;
            initChannel();
        }

        private void AddGroupButton_Click(object sender, EventArgs e)
        {
            var group = new Group()
            {
                Key = Guid.NewGuid(),
                Name = "Groupe " + (this._groupControls.Count + 1)
            };

            group.Id = this._groupRepository.InsertGroup(group);
            insertGroupInGroupPanel(_selectedLedControls, group);
        }

        private void insertGroupInGroupPanel(List<HLedControl> ledControls, Group group)
        {
            var groupPanel = new HGroupControl(group,
                ledControls,
                this._groupControls,
                _channelControl.ChannelMasterDimmerBar,
                _channelControl.ChannelMasterSpeedBar,
                _channelControl.ChannelFaderBar);
            groupPanel.GroupCommandPanel = this.GroupCommandPanel;
            groupPanel.NameGroupText.Text = group.Name;
            groupPanel.Group = group;
            this._groupControls.Add(groupPanel);
            this.GroupPanel.Controls.Add(groupPanel);
        }

        private void setSelectedGroups(List<HLedControl> selectedLeds)
        {
            foreach (var groupControl in _groupControls)
            {
                groupControl.SelectedLedControls = selectedLeds;
            }
        }

        private void DeleteLedMenuItem_Click(object sender, EventArgs e)
        {
            _selectedLedControls = _ledControls.Where(x => x.IsSelected).ToList();
            foreach (var ledControl in _selectedLedControls)
            {
                UniversePanel.Controls.Remove(ledControl);
                _ledRepository.DeleteLed(ledControl.Led.Key);
            }
        }

        private void UniversePanel_Click(object sender, EventArgs e)
        {
            foreach (var ledControl in _ledControls)
            {
                ledControl.SetSelected(false);
            }
        }

        private void PauseAllButton_Click(object sender, EventArgs e)
        {
            GroupCommandPanel.Visible = false;
            foreach (var groupControl in _groupControls)
            {
                groupControl.TimerAnimation.Stop();
                groupControl.PauseAutoScene();
            }
        }

        private void ControlForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control)
            {
                _ctrlPressed = true;
            }
            else
            {
                if (e.KeyCode == Keys.Space)
                {
                    PauseAllButton_Click(sender, e);
                }
                if (e.KeyCode == Keys.W)
                {
                    selectAllLeds();
                }
                if (_groupControls.Count > 0)
                {
                    if (e.KeyCode == Keys.D1 && _groupControls.Count > 0) _groupControls[0].SelectGroup(true);
                    if (e.KeyCode == Keys.D2 && _groupControls.Count > 1) _groupControls[1].SelectGroup(true);
                    if (e.KeyCode == Keys.D3 && _groupControls.Count > 2) _groupControls[2].SelectGroup(true);
                    if (e.KeyCode == Keys.D4 && _groupControls.Count > 3) _groupControls[3].SelectGroup(true);
                    if (e.KeyCode == Keys.D5 && _groupControls.Count > 4) _groupControls[4].SelectGroup(true);
                    if (e.KeyCode == Keys.D6 && _groupControls.Count > 5) _groupControls[5].SelectGroup(true);
                    if (e.KeyCode == Keys.D7 && _groupControls.Count > 6) _groupControls[6].SelectGroup(true);
                    if (e.KeyCode == Keys.D8 && _groupControls.Count > 7) _groupControls[7].SelectGroup(true);
                    if (e.KeyCode == Keys.D9 && _groupControls.Count > 8) _groupControls[8].SelectGroup(true);
                    if (e.KeyCode == Keys.D0 && _groupControls.Count > 9) _groupControls[9].SelectGroup(true);
                    var currentSelectedGroup = _groupControls.Where(x => x.IsSelected).FirstOrDefault();
                    if (currentSelectedGroup != null)
                    {
                        var scenePageIndex = currentSelectedGroup.SceneTabControl.SelectedIndex;
                        if (currentSelectedGroup.Group.ScenePages.Count > 0)
                        {
                            var scenePage = currentSelectedGroup.Group.ScenePages[scenePageIndex];
                            if (e.KeyCode == Keys.A && scenePage.Scenes.Count > 0) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[0]);
                            if (e.KeyCode == Keys.Z && scenePage.Scenes.Count > 1) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[1]);
                            if (e.KeyCode == Keys.E && scenePage.Scenes.Count > 2) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[2]);
                            if (e.KeyCode == Keys.R && scenePage.Scenes.Count > 3) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[3]);
                            if (e.KeyCode == Keys.T && scenePage.Scenes.Count > 4) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[4]);
                            if (e.KeyCode == Keys.Y && scenePage.Scenes.Count > 5) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[5]);
                            if (e.KeyCode == Keys.U && scenePage.Scenes.Count > 6) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[6]);
                            if (e.KeyCode == Keys.I && scenePage.Scenes.Count > 7) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[7]);
                            if (e.KeyCode == Keys.O && scenePage.Scenes.Count > 8) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[8]);
                            if (e.KeyCode == Keys.P && scenePage.Scenes.Count > 9) currentSelectedGroup.ChangeSceneChannel(scenePage.Scenes[9]);
                        }

                        if (currentSelectedGroup.Animations.Count > 0)
                        {
                            if (e.KeyCode == Keys.Q && currentSelectedGroup.Animations.Count > 0) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[0]);
                            if (e.KeyCode == Keys.S && currentSelectedGroup.Animations.Count > 1) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[1]);
                            if (e.KeyCode == Keys.D && currentSelectedGroup.Animations.Count > 2) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[2]);
                            if (e.KeyCode == Keys.F && currentSelectedGroup.Animations.Count > 3) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[3]);
                            if (e.KeyCode == Keys.G && currentSelectedGroup.Animations.Count > 4) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[4]);
                            if (e.KeyCode == Keys.H && currentSelectedGroup.Animations.Count > 5) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[5]);
                            if (e.KeyCode == Keys.J && currentSelectedGroup.Animations.Count > 6) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[6]);
                            if (e.KeyCode == Keys.K && currentSelectedGroup.Animations.Count > 7) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[7]);
                            if (e.KeyCode == Keys.L && currentSelectedGroup.Animations.Count > 8) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[8]);
                            if (e.KeyCode == Keys.M && currentSelectedGroup.Animations.Count > 9) currentSelectedGroup.PlayPauseAnimation(currentSelectedGroup.Animations[9]);
                        }
                    }
                }

            }
        }

        private void ControlForm_KeyUp(object sender, KeyEventArgs e)
        {
            if (_ctrlPressed)
            {
                _ctrlPressed = false;
            }
        }

        private void ComButton_Click(object sender, EventArgs e)
        {
            if (_serialPort == null || !_serialPort.IsOpen)
            {
                if (ComComboBox.SelectedItem == null)
                {
                    MessageBox.Show("Veuillez connecter l'interface DMX");
                }
                else
                {
                    string portName = ComComboBox.SelectedItem.ToString() ;
                    int baudRate = 250000;
                    _serialPort = new SerialPort(portName, baudRate);
                    _serialPort.Open();
                    ComButton.Text = "Se Déconnecter";
                    TimerSerial.Start();
                    MessageBox.Show($"Port \"{portName}\" connecté");
                }
            }
            else
            {
                _serialPort.Close();
                TimerSerial.Stop();
                ComButton.Text = "Se Connecter";
            }
        }

        private void TimerSerial_Tick(object sender, EventArgs e)
        {
            if (_serialPort.IsOpen)
            {
                var output = String.Concat(_ledControls.OrderBy(x => x.Led.ChannelBegin).Select(x => x.GetOutputString()).ToList());
                _serialPort.WriteLine(output);
            }
        }
    }
}
