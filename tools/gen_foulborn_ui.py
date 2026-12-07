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

out.append('// All The Commands - Item Creator tab layout, loaded into the tab\'s page with IUiService.CreateWindowInto.')
out.append('// Generated in the style of GmCommandsTab.ui (stock 3.29 controls only, unique sibling ids, no max_length on')
out.append('// TextBox). Combo boxes and the lists are created at runtime inside their *_host frames.')
blank(); out.append('<DEFINITIONS>'); blank()

out.append('const $w = 1390;'); blank()

begin('Frame','fb_tab_root',6,6,'$w',756,['mouse_enabled = true;','propagate_properties = false;'])

# Widths: source 340 | 8 | middle 542 | 8 | preview 492 = 1390. Button captions need about 12.5 units a character in
# Fonts.SmallNormalSC plus room on both sides; a caption that does not fit wraps onto a second line in 3.29.

# ---- toolbar ----
def toolbar():
    button('mode_unique_button',0,0,220,34,'Unique Template')
    button('mode_base_button',226,0,170,34,'Item Base')
    # Free mode: any modifier on any item, any number of them, any value (the server skips the rules).
    button('free_button',402,0,128,34,'Free: off')
    label('preset_caption',536,0,84,34,'Preset',colour=GOLD,align='MiddleRight')
    frame('preset_host',626,1,252,32)
    textbox('preset_name_box',884,1,168,32)
    button('preset_save_button',1058,0,76,34,'Save')
    button('preset_load_button',1138,0,76,34,'Load')
    button('preset_delete_button',1218,0,92,34,'Delete')
    button('preset_copy_button',1314,0,76,34,'Copy')
frame('toolbar',0,0,'$w',36,children=toolbar)

# ---- source panel (x 0, w 340) ----
def source():
    label('source_title',12,6,316,26,'UNIQUE TEMPLATE',font='Fonts.NormalSC',colour=GOLD,outline=True)
    textbox('source_search_box',10,36,244,32)
    button('source_clear_button',260,36,70,32,'Clear')
    # The class filter: a native ComboBox drops down only a few rows, so this button opens class_popup instead.
    begin('BasicButton','source_class_button',10,74,320,32,['mouse_enabled = true;','background_colour = argb( 236, 6, 6, 8 );',
        'pixel_border_colour = rgb( 92, 76, 56 );'])
    label('source_class_value',10,0,276,32,'All item classes',font='Fonts.Normal',colour='rgb( 236, 230, 218 )',mouse='false')
    label('source_class_arrow',290,0,26,32,'v',colour=GOLD,align='MiddleCentre',mouse='false')
    end()
    button('source_toggle_button',10,112,210,28,'Foulborn: only')
    label('source_count_label',226,112,104,28,'',font='Fonts.SmallNormal',colour=MUTED,align='MiddleRight')
    frame('source_list_panel',6,146,328,424,bg='argb( 232, 7, 7, 9 )',border='rgb( 62, 52, 40 )',
          children=lambda: frame('source_list_host',0,2,328,420))
    button('source_prev_button',10,576,54,28,'<')
    label('source_page_label',68,576,204,28,'',font='Fonts.SmallNormal',colour=MUTED,align='MiddleCentre')
    button('source_next_button',276,576,54,28,'>')
    divider('source_divider',10,610,320)
    label('source_sel_name',10,620,320,26,'Choose an item',font='Fonts.Normal',colour='rgb( 175, 96, 37 )')
    label('source_sel_base',10,646,320,22,'',font='Fonts.SmallNormal',colour=MUTED)
    label('source_sel_line_0',10,666,320,20,'',font='Fonts.SmallNormal',colour='rgb( 136, 136, 255 )')
    label('source_sel_line_1',10,686,320,20,'',font='Fonts.SmallNormal',colour='rgb( 136, 136, 255 )')
frame('source_panel',0,44,340,712,bg='argb( 232, 15, 13, 13 )',border='rgb( 80, 64, 46 )',children=source)

# ---- browser panel (x 348, w 542) ----
def browser():
    label('browser_title',12,6,270,24,'MODIFIER BROWSER',font='Fonts.NormalSC',colour=GOLD,outline=True)
    label('browser_hint',282,6,250,24,'',font='Fonts.SmallNormal',colour=MUTED,align='MiddleRight')
    frame('pool_host',10,34,262,30)
    frame('side_host',276,34,256,30)
    frame('tag_host',10,68,262,30)
    textbox('browser_search_box',276,68,256,30)
    frame('browser_list_panel',6,102,530,242,bg='argb( 232, 7, 7, 9 )',border='rgb( 62, 52, 40 )',
          children=lambda: frame('browser_list_host',0,1,530,240))
    button('browser_prev_button',10,348,44,28,'<')
    label('browser_page_label',58,348,180,28,'',font='Fonts.SmallNormal',colour=MUTED,align='MiddleCentre')
    button('browser_next_button',242,348,44,28,'>')
    button('browser_add_button',322,348,210,28,'Add to item',primary=True)
frame('browser_panel',348,44,542,382,bg='argb( 232, 15, 13, 13 )',border='rgb( 80, 64, 46 )',children=browser)

# ---- editor panel (x 348, w 542) ----
def editor():
    label('editor_title',12,6,236,24,'ITEM MODIFIERS',font='Fonts.NormalSC',colour=GOLD,outline=True)
    button('editor_allmax_button',252,4,92,26,'Max all')
    button('editor_allrand_button',348,4,92,26,'Roll all')
    button('editor_clear_button',444,4,88,26,'Clear')
    frame('editor_list_panel',6,34,530,182,bg='argb( 232, 7, 7, 9 )',border='rgb( 62, 52, 40 )',
          children=lambda: frame('editor_list_host',0,1,530,180))
    label('editor_range_label',10,220,522,22,'Select a modifier to edit its values',font='Fonts.SmallNormal',colour=MUTED)
    textbox('editor_values_box',10,246,190,32)
    button('editor_min_button',206,246,64,32,'Min')
    button('editor_max_button',274,246,64,32,'Max')
    button('editor_random_button',342,246,72,32,'Roll')
    button('editor_set_button',418,246,114,32,'Set',primary=True)
    button('editor_remove_button',10,284,127,30,'Remove')
    button('editor_fracture_button',141,284,127,30,'Fracture')
    button('editor_empower_button',272,284,127,30,'Empower')
    button('editor_info_button',403,284,129,30,'Details')
frame('editor_panel',348,432,542,324,bg='argb( 232, 15, 13, 13 )',border='rgb( 80, 64, 46 )',children=editor)

# ---- preview panel (x 898, w 492) ----
def preview():
    label('preview_title',0,6,492,22,'ITEM PREVIEW',font='Fonts.SmallNormalSC',colour=CAPTION,align='MiddleCentre')
    def header():
        label('preview_name',0,4,468,30,'',font='Fonts.LargeSC',colour='rgb( 175, 96, 37 )',align='MiddleCentre',outline=True)
        label('preview_base',0,34,468,26,'',font='Fonts.Normal',colour='rgb( 175, 96, 37 )',align='MiddleCentre')
    frame('preview_header',12,30,468,64,bg='argb( 240, 26, 14, 8 )',border='rgb( 132, 84, 44 )',children=header)
    label('preview_props',12,96,468,22,'',font='Fonts.SmallNormal',colour='rgb( 127, 127, 127 )',align='MiddleCentre')
    label('preview_flags',12,118,468,22,'',font='Fonts.SmallNormalSC',colour='rgb( 200, 110, 210 )',align='MiddleCentre')
    divider('preview_divider',30,142,432)
    frame('preview_list_panel',6,152,480,326,bg='argb( 236, 5, 4, 4 )',border='rgb( 62, 44, 30 )',
          children=lambda: frame('preview_list_host',0,2,480,322))
    label('preview_status',12,482,468,26,'',font='Fonts.SmallNormal',colour=MUTED)
    # Item level, quality and Apply; rarity (base items) and corruption; reset and refresh; generate.
    label('ilvl_caption',12,514,124,32,'Item level',font='Fonts.SmallNormalSC',colour=GOLD)
    textbox('ilvl_box',138,514,56,32)
    label('quality_caption',206,514,96,32,'Quality',font='Fonts.SmallNormalSC',colour=GOLD)
    textbox('quality_box',304,514,52,32)
    button('apply_props_button',364,514,116,32,'Apply')
    # Rarity (base items) and the Volatile Vaal Orb (uniques) share a place: only one of them is shown.
    frame('rarity_host',12,553,230,30)
    button('volatile_button',12,552,230,32,'Volatile: off')
    button('corrupt_button',250,552,230,32,'Corrupted: no')
    # Free mode only: the item's Vestigial and Foulborn flags, set by hand.
    button('vestigial_button',12,590,230,32,'Vestigial: no')
    button('foulborn_button',250,590,230,32,'Foulborn: auto')
    button('reset_button',12,628,88,32,'Reset')
    button('preview_refresh_button',104,628,96,32,'Refresh')
    # Item codes (free mode): Import puts the clipboard's code(s) on the item or into the inventory, Export copies the
    # item as a code, Edit loads the item held on the cursor (Generate then replaces it).
    button('code_import_button',204,628,92,32,'Import')
    button('code_export_button',300,628,92,32,'Export')
    button('code_held_button',396,628,84,32,'Edit')
    button('generate_button',12,666,468,40,'GENERATE ITEM',primary=True,font='Fonts.NormalSC')
frame('preview_panel',898,44,492,712,bg='argb( 236, 12, 9, 8 )',border='rgb( 150, 112, 70 )',children=preview)

# ---- class picker: every item class at once, in four columns of 16 rows; the root's last child, so it draws over the
# panels. The code sizes it to the rows it shows. ----
CLASS_COLUMN = 240
def class_popup():
    for i in range(4):
        frame(f'class_popup_host_{i}',5+i*CLASS_COLUMN,5,CLASS_COLUMN,480)
begin('Frame','class_popup',10,152,4*CLASS_COLUMN+10,490,['visible = false;','mouse_enabled = true;',
    'background_colour = argb( 250, 8, 8, 10 );','pixel_border_colour = rgb( 104, 86, 62 );'])
class_popup()
end()

end()
sys.stdout.reconfigure(encoding='utf-8')
print('\n'.join(out))
