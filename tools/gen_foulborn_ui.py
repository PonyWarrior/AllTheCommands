# Emits FoulbornTab.ui using only control patterns that GmCommandsTab.ui already proved on 3.29.
import sys
out=[]
ind=0
def w(s): out.append('\t'*ind+s)
def begin(kind, id, x, y, wd, h, extra=()):
    global ind
    w(f'begin {kind}'); ind+=1
    w(f'id = {id};'); w(f'location = {x}, {y};'); w(f'size = {wd}, {h};')
    for e in extra: w(e)
def end():
    global ind
    ind-=1; w('end')
def blank(): out.append('')

def label(id,x,y,wd,h,text,font='Fonts.SmallNormalSC',colour='rgb( 186, 160, 116 )',align='MiddleLeft',outline=False,mouse=None):
    ex=['auto_size = false;',f'text_align = {align};',f'font = {font};',f'foreground_colour = {colour};']
    if outline: ex.append('outline_colour = rgb( 0, 0, 0 );')
    if mouse is not None: ex.append(f'mouse_enabled = {mouse};')
    ex.append(f'text = "{text}";')
    begin('Label',id,x,y,wd,h,ex); end()

def frame(id,x,y,wd,h,bg=None,border=None,visible=None,children=None,background=None):
    ex=[]
    if visible is not None: ex.append(f'visible = {visible};')
    if background: ex.append(f'background = "{background}", stretch;')
    if bg: ex.append(f'background_colour = {bg};')
    if border: ex.append(f'pixel_border_colour = {border};')
    begin('Frame',id,x,y,wd,h,ex)
    if children: children()
    end()

def divider(id,x,y,wd):
    frame(id,x,y,wd,8,background='Art/2DArt/UIImages/InGame/Divider')

def button(id,x,y,wd,h,text,primary=False,font='Fonts.SmallNormalSC'):
    bg='argb( 240, 52, 30, 22 )' if primary else 'argb( 236, 30, 26, 24 )'
    border='rgb( 168, 122, 72 )' if primary else 'rgb( 104, 86, 62 )'
    colour='rgb( 236, 214, 170 )' if primary else 'rgb( 206, 190, 160 )'
    begin('BasicButton',id,x,y,wd,h,['mouse_enabled = true;',f'background_colour = {bg};',f'pixel_border_colour = {border};'])
    label(id.replace('_button','')+'_label',0,0,wd,h,text,font=font,colour=colour,align='MiddleCentre',mouse='false')
    end()

def textbox(id,x,y,wd,h):
    begin('TextBox',id,x,y,wd,h,['font = Fonts[ "TextBox" ].Normal;','caret_colour = Colours.White;',
        'foreground_colour = rgb( 236, 230, 218 );','background_colour = argb( 236, 6, 6, 8 );',
        'pixel_border_colour = rgb( 92, 76, 56 );','text = "";'])
    end()

CAPTION='rgb( 150, 92, 70 )'
GOLD='rgb( 210, 176, 116 )'
MUTED='rgb( 128, 118, 102 )'
TEXT='rgb( 196, 188, 172 )'

out.append('// All The Commands - Foulborn Creator tab layout, loaded into the tab\'s page with IUiService.CreateWindowInto.')
out.append('// Generated in the style of GmCommandsTab.ui (stock 3.29 controls only, unique sibling ids, no max_length on')
out.append('// TextBox). Combo boxes and the lists are created at runtime inside their *_host frames.')
blank(); out.append('<DEFINITIONS>'); blank()

out.append('const $w = 1390;'); blank()

begin('Frame','fb_tab_root',6,6,'$w',756,['mouse_enabled = true;','propagate_properties = false;'])

# ---- toolbar ----
def toolbar():
    button('mode_unique_button',0,0,190,34,'Unique Template')
    button('mode_base_button',196,0,160,34,'Item Base')
    label('preset_caption',600,0,70,34,'Preset',colour=GOLD,align='MiddleRight')
    frame('preset_host',678,1,250,32)
    textbox('preset_name_box',934,1,170,32)
    button('preset_save_button',1110,0,64,34,'Save')
    button('preset_load_button',1178,0,64,34,'Load')
    button('preset_delete_button',1246,0,70,34,'Delete')
    button('preset_copy_button',1320,0,70,34,'Copy')
frame('toolbar',0,0,'$w',36,children=toolbar)

# ---- source panel (x 0, w 330) ----
def source():
    label('source_title',12,6,306,26,'UNIQUE TEMPLATE',font='Fonts.NormalSC',colour=GOLD,outline=True)
    textbox('source_search_box',10,36,236,32)
    button('source_clear_button',252,36,68,32,'Clear')
    frame('source_class_host',10,74,310,32)
    button('source_toggle_button',10,112,170,28,'Foulborn only')
    label('source_count_label',184,112,136,28,'',font='Fonts.SmallNormal',colour=MUTED,align='MiddleRight')
    frame('source_list_panel',6,146,318,424,bg='argb( 232, 7, 7, 9 )',border='rgb( 62, 52, 40 )',
          children=lambda: frame('source_list_host',0,2,318,420))
    button('source_prev_button',10,576,54,28,'<')
    label('source_page_label',68,576,194,28,'',font='Fonts.SmallNormal',colour=MUTED,align='MiddleCentre')
    button('source_next_button',266,576,54,28,'>')
    divider('source_divider',10,610,310)
    label('source_sel_name',10,620,310,26,'Choose an item',font='Fonts.Normal',colour='rgb( 175, 96, 37 )')
    label('source_sel_base',10,646,310,22,'',font='Fonts.SmallNormal',colour=MUTED)
    label('source_sel_line_0',10,666,310,20,'',font='Fonts.SmallNormal',colour='rgb( 136, 136, 255 )')
    label('source_sel_line_1',10,686,310,20,'',font='Fonts.SmallNormal',colour='rgb( 136, 136, 255 )')
frame('source_panel',0,44,330,712,bg='argb( 232, 15, 13, 13 )',border='rgb( 80, 64, 46 )',children=source)

# ---- browser panel (x 338, w 520) ----
def browser():
    label('browser_title',12,6,300,24,'MODIFIER BROWSER',font='Fonts.NormalSC',colour=GOLD,outline=True)
    label('browser_hint',316,6,194,24,'',font='Fonts.SmallNormal',colour=MUTED,align='MiddleRight')
    frame('pool_host',10,34,248,30)
    frame('side_host',262,34,248,30)
    frame('tag_host',10,68,248,30)
    textbox('browser_search_box',262,68,248,30)
    frame('browser_list_panel',6,102,508,242,bg='argb( 232, 7, 7, 9 )',border='rgb( 62, 52, 40 )',
          children=lambda: frame('browser_list_host',0,1,508,240))
    button('browser_prev_button',10,348,44,28,'<')
    label('browser_page_label',58,348,170,28,'',font='Fonts.SmallNormal',colour=MUTED,align='MiddleCentre')
    button('browser_next_button',232,348,44,28,'>')
    button('browser_add_button',310,348,200,28,'Add to item',primary=True)
frame('browser_panel',338,44,520,382,bg='argb( 232, 15, 13, 13 )',border='rgb( 80, 64, 46 )',children=browser)

# ---- editor panel (x 338, w 520) ----
def editor():
    label('editor_title',12,6,190,24,'ITEM MODIFIERS',font='Fonts.NormalSC',colour=GOLD,outline=True)
    button('editor_allmax_button',214,4,96,26,'Max all')
    button('editor_allrand_button',314,4,96,26,'Roll all')
    button('editor_clear_button',414,4,96,26,'Clear')
    frame('editor_list_panel',6,34,508,182,bg='argb( 232, 7, 7, 9 )',border='rgb( 62, 52, 40 )',
          children=lambda: frame('editor_list_host',0,1,508,180))
    label('editor_range_label',10,220,500,22,'Select a modifier to edit its values',font='Fonts.SmallNormal',colour=MUTED)
    textbox('editor_values_box',10,246,190,32)
    button('editor_min_button',206,246,64,32,'Min')
    button('editor_max_button',274,246,64,32,'Max')
    button('editor_random_button',342,246,76,32,'Roll')
    button('editor_set_button',422,246,88,32,'Set',primary=True)
    button('editor_remove_button',10,284,120,30,'Remove')
    button('editor_fracture_button',136,284,120,30,'Fracture')
    button('editor_empower_button',262,284,120,30,'Empower')
    button('editor_info_button',388,284,122,30,'Details')
frame('editor_panel',338,432,520,324,bg='argb( 232, 15, 13, 13 )',border='rgb( 80, 64, 46 )',children=editor)

# ---- preview panel (x 866, w 524) ----
def preview():
    label('preview_title',0,6,524,22,'ITEM PREVIEW',font='Fonts.SmallNormalSC',colour=CAPTION,align='MiddleCentre')
    def header():
        label('preview_name',0,4,500,30,'',font='Fonts.LargeSC',colour='rgb( 175, 96, 37 )',align='MiddleCentre',outline=True)
        label('preview_base',0,34,500,26,'',font='Fonts.Normal',colour='rgb( 175, 96, 37 )',align='MiddleCentre')
    frame('preview_header',12,30,500,64,bg='argb( 240, 26, 14, 8 )',border='rgb( 132, 84, 44 )',children=header)
    label('preview_props',12,96,500,22,'',font='Fonts.SmallNormal',colour='rgb( 127, 127, 127 )',align='MiddleCentre')
    label('preview_flags',12,118,500,22,'',font='Fonts.SmallNormalSC',colour='rgb( 200, 110, 210 )',align='MiddleCentre')
    divider('preview_divider',30,142,464)
    frame('preview_list_panel',6,152,512,424,bg='argb( 236, 5, 4, 4 )',border='rgb( 62, 44, 30 )',
          children=lambda: frame('preview_list_host',0,2,512,420))
    label('preview_status',12,580,500,24,'',font='Fonts.SmallNormal',colour=MUTED)
    label('ilvl_caption',12,608,84,32,'Item level',font='Fonts.SmallNormalSC',colour=GOLD)
    textbox('ilvl_box',98,608,56,32)
    label('quality_caption',164,608,66,32,'Quality',font='Fonts.SmallNormalSC',colour=GOLD)
    textbox('quality_box',232,608,50,32)
    frame('rarity_host',290,609,110,30)
    button('apply_props_button',406,608,106,32,'Apply')
    button('corrupt_button',12,646,160,30,'Corrupted: no')
    button('reset_button',178,646,160,30,'Reset all')
    button('preview_refresh_button',344,646,168,30,'Refresh preview')
    button('generate_button',12,682,500,40,'GENERATE ITEM',primary=True,font='Fonts.NormalSC')
frame('preview_panel',866,44,524,712,bg='argb( 236, 12, 9, 8 )',border='rgb( 150, 112, 70 )',children=preview)

end()
sys.stdout.reconfigure(encoding='utf-8')
print('\n'.join(out))
