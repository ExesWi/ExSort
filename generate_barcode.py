#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Скрипт для генерации QR-кода и создания Word документа
Требуемые библиотеки:
    pip install qrcode[pil] Pillow python-docx
"""

import os
import sys
import uuid
import datetime
import random
import qrcode
from PIL import Image, ImageDraw, ImageFont
from docx import Document
from docx.shared import Inches, Pt
from docx.enum.text import WD_ALIGN_PARAGRAPH

def create_qrcode_with_text(qr_value, text="Ex", size=400):
    """
    Создает изображение QR-кода с текстом в центре
    
    Args:
        qr_value: Значение для QR-кода
        text: Текст для отображения в центре (по умолчанию "Ex")
        size: Размер QR-кода в пикселях (по умолчанию 400)
    
    Returns:
        PIL.Image: Изображение QR-кода с текстом
    """
    # Создаем QR-код
    qr = qrcode.QRCode(
        version=1,
        error_correction=qrcode.constants.ERROR_CORRECT_H,  # Высокая коррекция ошибок для размещения текста
        box_size=10,
        border=4,
    )
    qr.add_data(qr_value)
    qr.make(fit=True)
    
    # Создаем изображение QR-кода
    qr_image = qr.make_image(fill_color="black", back_color="white")
    
    # Конвертируем в RGB, если нужно
    if qr_image.mode != 'RGB':
        qr_image = qr_image.convert('RGB')
    
    # Изменяем размер до нужного
    qr_image = qr_image.resize((size, size), Image.Resampling.LANCZOS)
    
    # Получаем размеры изображения
    width, height = qr_image.size
    
    # Добавляем текст "Ex" в центре QR-кода
    draw = ImageDraw.Draw(qr_image)
    
    # Пытаемся использовать системный шрифт
    try:
        # Для Windows
        if sys.platform == 'win32':
            font_path = "C:/Windows/Fonts/arial.ttf"
            if os.path.exists(font_path):
                # Используем больший размер шрифта для QR-кода
                font = ImageFont.truetype(font_path, 48)
            else:
                font = ImageFont.load_default()
        # Для Linux
        elif sys.platform == 'linux':
            font = ImageFont.truetype("/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf", 48)
        # Для macOS
        elif sys.platform == 'darwin':
            font = ImageFont.truetype("/System/Library/Fonts/Helvetica.ttc", 48)
        else:
            font = ImageFont.load_default()
    except:
        font = ImageFont.load_default()
    
    # Вычисляем позицию текста (центр по горизонтали и вертикали)
    text_bbox = draw.textbbox((0, 0), text, font=font)
    text_width = text_bbox[2] - text_bbox[0]
    text_height = text_bbox[3] - text_bbox[1]
    
    # Позиция текста: по центру QR-кода
    text_x = (width - text_width) // 2
    text_y = (height - text_height) // 2
    
    # Рисуем белый прямоугольник под текстом для лучшей читаемости
    padding = 8
    draw.rectangle(
        [text_x - padding, text_y - padding, text_x + text_width + padding, text_y + text_height + padding],
        fill='white',
        outline='black',
        width=3
    )
    
    # Рисуем текст
    draw.text((text_x, text_y), text, fill='black', font=font)
    
    return qr_image

def create_word_document(qr_value, output_path="qrcode_document.docx", text="Ex"):
    """
    Создает Word документ с QR-кодом
    
    Args:
        qr_value: Значение для QR-кода
        output_path: Путь к выходному файлу
        text: Текст для отображения в центре QR-кода
    """
    # Создаем документ
    doc = Document()
    
    # Добавляем заголовок
    heading = doc.add_heading('QR-код', 0)
    heading.alignment = WD_ALIGN_PARAGRAPH.CENTER
    
    # Создаем изображение QR-кода
    qr_image = create_qrcode_with_text(qr_value, text, size=400)
    
    # Сохраняем изображение во временный файл
    temp_image_path = "temp_qrcode.png"
    qr_image.save(temp_image_path, "PNG")
    
    try:
        # Добавляем изображение в документ
        paragraph = doc.add_paragraph()
        paragraph.alignment = WD_ALIGN_PARAGRAPH.CENTER
        
        # Вставляем изображение (3 дюйма для QR-кода)
        doc.add_picture(temp_image_path, width=Inches(3))
        
        # Добавляем значение QR-кода под изображением
        value_paragraph = doc.add_paragraph()
        value_paragraph.alignment = WD_ALIGN_PARAGRAPH.CENTER
        value_paragraph.add_run(f"Значение: {qr_value}").bold = True
        value_paragraph.paragraph_format.space_before = Pt(12)
        
        # Сохраняем документ
        doc.save(output_path)
        print(f"✓ Документ успешно создан: {output_path}")
        
    finally:
        # Удаляем временный файл
        if os.path.exists(temp_image_path):
            os.remove(temp_image_path)

def generate_unique_qrcode():
    """
    Генерирует уникальный QR-код
    
    Returns:
        str: Уникальное значение для QR-кода
    """
    # Используем комбинацию: дата/время + случайное число + UUID (первые 8 символов)
    timestamp = datetime.datetime.now().strftime("%Y%m%d%H%M%S")
    random_num = random.randint(1000, 9999)
    uuid_part = str(uuid.uuid4()).replace('-', '')[:8].upper()
    
    # Формат: EX + timestamp + random + UUID
    # QR-код может содержать до 2953 байт данных, так что можем использовать полный формат
    qr_value = f"EX{timestamp}{random_num}{uuid_part}"
    
    return qr_value

def get_output_directory():
    """
    Получает директорию для сохранения файлов
    
    Returns:
        str: Путь к директории
    """
    # По умолчанию сохраняем в папку "qrcodes" в текущей директории
    output_dir = os.path.join(os.getcwd(), "qrcodes")
    
    # Создаем директорию, если её нет
    if not os.path.exists(output_dir):
        os.makedirs(output_dir)
        print(f"✓ Создана директория: {output_dir}")
    
    return output_dir

def main():
    """Основная функция"""
    # Проверяем аргументы
    if len(sys.argv) > 1 and sys.argv[1] in ['-h', '--help', 'help']:
        print("Использование:")
        print("  python generate_barcode.py                    # Генерирует уникальный QR-код")
        print("  python generate_barcode.py <значение>          # Использует указанное значение")
        print("  python generate_barcode.py <значение> <путь>   # Указывает путь к выходному файлу")
        print("\nОпции:")
        print("  --auto, -a    Автоматически генерировать уникальный QR-код (по умолчанию)")
        print("  --dir, -d      Указать директорию для сохранения (по умолчанию: ./qrcodes/)")
        print("\nПримеры:")
        print("  python generate_barcode.py")
        print("  python generate_barcode.py 123456789")
        print("  python generate_barcode.py --dir C:/QRCodes/")
        print("  python generate_barcode.py 123456789 C:/QRCodes/my_qrcode.docx")
        sys.exit(0)
    
    # Определяем режим работы
    auto_generate = True
    qr_value = None
    output_path = None
    output_dir = None
    
    # Парсим аргументы
    i = 1
    while i < len(sys.argv):
        arg = sys.argv[i]
        
        if arg in ['--auto', '-a']:
            auto_generate = True
            i += 1
        elif arg in ['--dir', '-d']:
            if i + 1 < len(sys.argv):
                output_dir = sys.argv[i + 1]
                i += 2
            else:
                print("✗ Ошибка: укажите путь к директории после --dir")
                sys.exit(1)
        elif not arg.startswith('-'):
            if qr_value is None:
                qr_value = arg
                auto_generate = False
            elif output_path is None:
                output_path = arg
            i += 1
        else:
            i += 1
    
    # Генерируем уникальный QR-код, если не указан
    if auto_generate or qr_value is None:
        qr_value = generate_unique_qrcode()
        print(f"✓ Сгенерирован уникальный QR-код: {qr_value}")
    
    # Определяем путь к выходному файлу
    if output_path is None:
        # Используем указанную директорию или директорию по умолчанию
        if output_dir is None:
            output_dir = get_output_directory()
        else:
            # Создаем указанную директорию, если её нет
            if not os.path.exists(output_dir):
                os.makedirs(output_dir)
                print(f"✓ Создана директория: {output_dir}")
        
        # Генерируем имя файла на основе QR-кода и времени
        timestamp = datetime.datetime.now().strftime("%Y%m%d_%H%M%S")
        filename = f"qrcode_{qr_value[:15]}_{timestamp}.docx"
        output_path = os.path.join(output_dir, filename)
    
    print(f"Генерация QR-кода для значения: {qr_value}")
    print(f"Текст в центре: Ex")
    print(f"Выходной файл: {output_path}")
    print()
    
    try:
        create_word_document(qr_value, output_path, "Ex")
        print(f"\n✓ Файл успешно создан: {os.path.abspath(output_path)}")
    except Exception as e:
        print(f"✗ Ошибка: {e}")
        import traceback
        traceback.print_exc()
        sys.exit(1)

if __name__ == "__main__":
    main()

